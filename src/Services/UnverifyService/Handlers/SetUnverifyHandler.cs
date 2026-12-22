using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using UnverifyService.Core.Entity;
using UnverifyService.Models;
using GrillBot.Contracts.AuditLog.Events.Create;
using Discord;
using GrillBot.Core.Extensions.Discord;
using GrillBot.Core.Infrastructure.Auth;
using GrillBot.Services.Common.Discord;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using UnverifyService.Actions;
using GrillBot.Contracts.Unverify;
using GrillBot.Core.AsyncMessaging.Errors;
using Wolverine;
using Wolverine.Attributes;

namespace UnverifyService.Handlers;

/// <summary>
/// Removes a user's roles and channel permissions on Discord and records the unverify.
/// <para>
/// It runs in its own transaction instead of Wolverine's, because it has to give the access back when that
/// transaction cannot be committed.
/// </para>
/// </summary>
[NonTransactional]
public partial class SetUnverifyHandler(
    UnverifyContext dbContext,
    IServiceProvider serviceProvider,
    CheckUnverifyRequirementsAction _unverifyCheck,
    DiscordManager _discordManager,
    MessageOutbox<UnverifyContext> _outbox
) : UnverifyServiceBaseHandler(dbContext, serviceProvider)
{
    private static readonly JsonSerializerOptions _serializerOptions = new() { WriteIndented = false };

    public async Task HandleAsync(SetUnverifyMessage message, Envelope envelope, CancellationToken cancellationToken)
    {
        var currentUser = await TryGetCurrentUserAsync(envelope);
        if (currentUser is null)
            return;

        var isValidUnverify = await CheckUnverifyRequirementsAsync(message, currentUser, cancellationToken);
        if (!isValidUnverify)
            return;

        var session = await CreateSessionAsync(message, cancellationToken);
        if (message.Request.TestRun)
        {
            await Publisher.PublishAsync(new RecalculateMetricsMessage());
            await Publisher.PublishAsync(await CreateChannelMessageAsync(session, message, currentUser, cancellationToken));
            return;
        }

        var accessChanged = false;

        try
        {
            await _outbox.SaveAndPublishAsync(async () =>
            {
                var logItem = await LogUnverifyAsync(session, currentUser, cancellationToken);

                accessChanged = true;
                await ProcessUnverifySetAsync(session, logItem, cancellationToken);

                return await CreateNotificationsAsync(session, logItem, message, currentUser, cancellationToken);
            }, cancellationToken);
        }
        catch (Exception ex) when (accessChanged)
        {
            Logger.LogError(ex, "An error occured while removing access to {FullName}", session.TargetUser.GetFullName());
            await RollbackAccessAsync(session, cancellationToken);

            // The access was rolled back, so the whole message can be safely replayed.
            throw new TransientMessageException("Unable to remove access, the unverify will be retried.", ex);
        }
    }

    private async Task<bool> CheckUnverifyRequirementsAsync(SetUnverifyMessage message, ICurrentUserProvider currentUser, CancellationToken cancellationToken = default)
    {
        _unverifyCheck.Init(null!, [message.Request], currentUser);
        _unverifyCheck.SetCancellationToken(cancellationToken);

        var unverifyCheckResult = await _unverifyCheck.ProcessAsync();
        if (unverifyCheckResult.StatusCode == StatusCodes.Status200OK)
            return true;

        var logData = JsonSerializer.Serialize(unverifyCheckResult.Data, _serializerOptions);
        var logRequest = new LogRequest(LogType.Warning, DateTime.UtcNow, message.Request.GuildId.ToString(), message.Request.UserId.ToString())
        {
            LogMessage = new(
                $"Unverify request does not meet the requirements.\n{logData}",
                "UnverifyService",
                GetType().Name
            )
        };

        await Publisher.PublishAsync(new CreateItemsMessage(logRequest));
        return false;
    }

    private async Task<UnverifySession> CreateSessionAsync(SetUnverifyMessage message, CancellationToken cancellationToken = default)
    {
        var request = message.Request;
        var guild = (await _discordManager.GetGuildAsync(request.GuildId, false, cancellationToken))!;
        var targetUser = (await _discordManager.GetGuildUserAsync(request.GuildId, request.UserId, cancellationToken))!;
        var reason = request.IsSelfUnverify ? null : (request.Reason ?? "").Trim();
        var keepablesQuery = DbContext.SelfUnverifyKeepables.AsNoTracking().GroupBy(o => o.Group);
        var keepables = await ContextHelper.ReadToDictionaryAsync(keepablesQuery, o => o.Key, o => o.Select(x => x.Name).ToList(), cancellationToken);
        var guildQuery = DbContext.Guilds.AsNoTracking().Where(o => o.GuildId == request.GuildId);
        var guildEntity = await ContextHelper.ReadFirstOrDefaultEntityAsync(guildQuery, cancellationToken);
        var mutedRole = guildEntity?.MuteRoleId == null ? null : guild.GetRole(guildEntity.MuteRoleId.Value);
        var dbUserQuery = DbContext.Users.AsNoTracking().Where(o => o.Id == targetUser.Id);
        var dbUser = await ContextHelper.ReadFirstOrDefaultEntityAsync(dbUserQuery, cancellationToken);

        var session = new UnverifySession(targetUser, dbUser, DateTime.UtcNow, request.EndAtUtc, reason, request.IsSelfUnverify);

        await ProcessRolesAsync(session, keepables, mutedRole, request.RequiredKeepables, cancellationToken);
        await ProcessChannelsAsync(session, request.RequiredKeepables, cancellationToken);

        return session;
    }

    private async Task ProcessRolesAsync(
        UnverifySession session,
        Dictionary<string, List<string>> keepableDefinitions,
        IRole? mutedRole,
        List<string> requiredKeepables,
        CancellationToken cancellationToken = default
    )
    {
        session.RolesToRemove.AddRange(session.TargetUser.GetRoles());

        // Skip roles higher than bot for selfunverify purposes.
        if (session.IsSelfUnverify)
        {
            var botUser = (await _discordManager.GetGuildUserAsync(session.TargetUser.GuildId, _discordManager.CurrentUser.Id, cancellationToken))!;
            var botRolePosition = botUser.GetRoles().Max(o => o.Position);
            var rolesToKeep = session.RolesToRemove.FindAll(o => o.Position >= botRolePosition);

            if (rolesToKeep.Count > 0)
            {
                session.RolesToKeep.AddRange(rolesToKeep);
                session.RolesToRemove.RemoveAll(o => rolesToKeep.Exists(x => x.Id == o.Id));
            }
        }

        // Do not try remove muted role and roles managed by discord.
        var unavailableRoles = session.RolesToRemove.FindAll(o => o.IsManaged || (mutedRole is not null && o.Id == mutedRole.Id));
        if (unavailableRoles.Count > 0)
        {
            session.RolesToKeep.AddRange(unavailableRoles);
            session.RolesToRemove.RemoveAll(o => unavailableRoles.Exists(x => x.Id == o.Id));

            // Keep muting role while access returning.
            session.MutedRole = mutedRole;
        }

        foreach (var keepable in requiredKeepables)
        {
            var role = session.RolesToRemove.Find(o => string.Equals(o.Name, keepable, StringComparison.InvariantCultureIgnoreCase));

            if (role is not null)
            {
                session.RolesToKeep.Add(role);
                session.RolesToRemove.Remove(role);
                continue;
            }

            foreach (var groupKey in keepableDefinitions.Where(o => o.Value.Contains(keepable)).Select(o => o.Key))
            {
                role = session.RolesToRemove.Find(o => string.Equals(o.Name, groupKey == "_" ? keepable : groupKey, StringComparison.InvariantCultureIgnoreCase));
                if (role is null)
                    continue;

                session.RolesToKeep.Add(role);
                session.RolesToRemove.Remove(role);
            }
        }
    }

    private static async Task ProcessChannelsAsync(
        UnverifySession session,
        List<string> requiredKeepables,
        CancellationToken cancellationToken = default
    )
    {
        var channels = (await session.TargetUser.Guild.GetChannelsAsync(options: new() { CancelToken = cancellationToken })).ToList();
        channels = channels.FindAll(o => o is (IVoiceChannel or ITextChannel or IForumChannel) and not IThreadChannel); // Select channels, but ignore threads.

        var channelsToRemove = channels
            .Select(channel => (channel, channel.GetPermissionOverwrite(session.TargetUser) ?? OverwritePermissions.InheritAll))
            .Where(o => o.Item2.AllowValue > 0 || o.Item2.DenyValue > 0);

        session.ChannelsToRemove.AddRange(channelsToRemove);
        foreach (var keepable in requiredKeepables)
        {
            foreach (var overwrite in session.ChannelsToRemove.ToList())
            {
                if (!string.Equals(overwrite.Item1.Name, keepable, StringComparison.InvariantCultureIgnoreCase))
                    continue;

                session.ChannelsToKeep.Add(overwrite);
                session.ChannelsToRemove.RemoveAll(o => o.Item1.Id == overwrite.Item1.Id);
            }
        }
    }
}
