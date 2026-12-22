using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Core.AsyncMessaging.Extensions;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using UnverifyService.Models;
using GrillBot.Contracts.AuditLog.Events.Create;
using Discord;
using GrillBot.Core.Extensions;
using GrillBot.Core.Extensions.Discord;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Contracts.Bot;
using GrillBot.Contracts.Bot.Events.Messages;
using GrillBot.Services.Common.Discord;
using GrillBot.Services.Common.Infrastructure.Api;
using Microsoft.EntityFrameworkCore;
using UnverifyService.Core.Entity;
using UnverifyService.Core.Entity.Logs;
using GrillBot.Contracts.Unverify.Enums;
using GrillBot.Contracts.Unverify;
using GrillBot.Contracts.Unverify.Responses;
using GrillBot.Contracts.UserManagement.Events;
using Wolverine;


namespace UnverifyService.Actions;

public class RemoveUnverifyAction(
    IServiceProvider serviceProvider,
    DiscordManager _discordManager,
    IMessageBus _rabbitPublisher,
    MessageOutbox<UnverifyContext> _outbox
) : ApiAction<UnverifyContext>(serviceProvider)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        if (!CurrentUser.IsLogged)
            return new ApiResult(StatusCodes.Status403Forbidden, new { Message = "User is not logged. Missing Authorization token" });

        var guildId = GetParameter<ulong>(0);
        var userId = GetParameter<ulong>(1);
        var isForceRemove = GetOptionalParameter<bool>(2);
        var isAutoRemove = CurrentUser.Id == _discordManager.CurrentUser.Id.ToString();

        IGuildUser? targetUser = null;
        try
        {
            targetUser = await _discordManager.GetGuildUserAsync(guildId, userId, CancellationToken);
            if (targetUser is null)
                return ApiResult.NotFound(new RemoveUnverifyResponse("Unverify/DestUserNotFound", 0, 0));

            var unverify = await FindUnverifyAsync(guildId, userId);
            if (unverify is null)
                return ApiResult.NotFound(new RemoveUnverifyResponse(new("Unverify/Message/RemoveAccessUnverifyNotFound", [targetUser.GetDisplayName()]), 0, 0));

            var session = await CreateUnverifySessionAsync(targetUser, unverify);
            await WriteToLogAsync(session, unverify, isAutoRemove, isForceRemove);

            if (!isForceRemove)
            {
                if (
                    session.MutedRole is not null &&
                    session.TargetUser.RoleIds.Contains(session.MutedRole.Id) &&
                    !session.KeepMutedRole
                )
                {
                    await session.TargetUser.RemoveRoleAsync(session.MutedRole);
                }

                foreach (var channel in session.ChannelsToRemove)
                    await channel.Item1.AddPermissionOverwriteAsync(session.TargetUser, channel.Item2, new() { CancelToken = CancellationToken });
                await session.TargetUser.AddRolesAsync(session.RolesToRemove, new() { CancelToken = CancellationToken });
            }

            var notifications = CreateNotifications(session, unverify, isAutoRemove, isForceRemove);

            try
            {
                await _outbox.SaveAndPublishAsync(async () =>
                {
                    ContextHelper.DbContext.Remove(unverify);
                    await ContextHelper.SaveChangesAsync(CancellationToken);
                    return notifications;
                }, CancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                var logRequest = new LogRequest(LogType.Warning, DateTime.UtcNow, unverify.LogItem.GuildId.ToString(), CurrentUser.Id)
                {
                    LogMessage = new LogMessageRequest(
                        $"A database error occured while processing unverify.\n{ex}",
                        "UnverifyService",
                        nameof(RemoveUnverifyAction)
                    )
                };

                // Something else has removed the unverify meanwhile, so the notifications are still true.
                await _rabbitPublisher.PublishAsync(new CreateItemsMessage(logRequest));
                await _rabbitPublisher.PublishAllAsync(notifications);
            }

            return CreateSuccessResponse(session);
        }
        catch (Exception ex) when (!isAutoRemove)
        {
            var response = new RemoveUnverifyResponse(
                new LocalizedMessageContent("Unverify/Message/ManuallyRemoveFailed", [targetUser?.GetDisplayName() ?? "", ex.Message]),
                0, 0
            );

            return new ApiResult(StatusCodes.Status500InternalServerError, response);
        }
        finally
        {
            await RecalculateMetricsAsync();
        }
    }

    private Task<ActiveUnverify?> FindUnverifyAsync(ulong guildId, ulong userId)
    {
        var query = ContextHelper.DbContext.ActiveUnverifies
            .Include(o => o.LogItem.SetOperation).ThenInclude(o => o!.Roles)
            .Include(o => o.LogItem.SetOperation).ThenInclude(o => o!.Channels)
            .Where(o => o.LogItem.GuildId == guildId && o.LogItem.ToUserId == userId)
            .AsSplitQuery();

        return ContextHelper.ReadFirstOrDefaultEntityAsync(query, CancellationToken);
    }

    private async Task<UnverifySession> CreateUnverifySessionAsync(IGuildUser targetUser, ActiveUnverify unverify)
    {
        var targetUserQuery = ContextHelper.DbContext.Users.AsNoTracking().Where(o => o.Id == targetUser.Id);
        var targetUserEntity = await ContextHelper.ReadFirstOrDefaultEntityAsync(targetUserQuery, CancellationToken);
        var isSelfUnverify = unverify.LogItem.OperationType == UnverifyOperationType.SelfUnverify;
        var guildEntityQuery = ContextHelper.DbContext.Guilds.AsNoTracking().Where(o => o.GuildId == targetUser.GuildId);
        var guildEntity = await ContextHelper.ReadFirstOrDefaultEntityAsync(guildEntityQuery, CancellationToken);

        var session = new UnverifySession(targetUser, targetUserEntity, unverify.StartAtUtc, unverify.EndAtUtc, unverify.LogItem.SetOperation!.Reason, isSelfUnverify)
        {
            MutedRole = guildEntity?.MuteRoleId is null ? null : targetUser.Guild.GetRole(guildEntity.MuteRoleId.Value)
        };

        foreach (var logRole in unverify.LogItem.SetOperation.Roles)
        {
            var role = targetUser.Guild.GetRole(logRole.RoleId);

            if (logRole.IsKept)
                session.RolesToKeep.Add(role);
            else
                session.RolesToRemove.Add(role);
        }

        foreach (var logChannel in unverify.LogItem.SetOperation.Channels)
        {
            var guildChannel = await targetUser.Guild.GetChannelAsync(logChannel.ChannelId, options: new() { CancelToken = CancellationToken });
            if (guildChannel is null)
                continue;

            if (logChannel.IsKept)
                session.ChannelsToKeep.Add((guildChannel, logChannel.Perms));
            else
                session.ChannelsToRemove.Add((guildChannel, logChannel.Perms));
        }

        return session;
    }

    private async Task WriteToLogAsync(UnverifySession session, ActiveUnverify unverify, bool isAutoRemove, bool isForceRemove)
    {
        var currentUserId = CurrentUser.Id.ToUlong();
        var botUserQuery = ContextHelper.DbContext.Users.Where(o => o.Id == currentUserId);
        var botUserEntity = await ContextHelper.ReadFirstOrDefaultEntityAsync(botUserQuery, CancellationToken);

        var logItem = new UnverifyLogItem
        {
            CreatedAt = DateTime.UtcNow,
            FromUserId = currentUserId,
            GuildId = unverify.LogItem.GuildId,
            Id = Guid.NewGuid(),
            OperationType = isAutoRemove ? UnverifyOperationType.AutoRemove : UnverifyOperationType.ManualRemove,
            ParentLogItem = unverify.LogItem,
            ParentLogItemId = unverify.LogSetId,
            ToUserId = session.TargetUser.Id,
            RemoveOperation = new UnverifyLogRemoveOperation
            {
                Force = isForceRemove,
                IsFromWeb = CurrentUser.Role != "Command" && !isAutoRemove,
                Language = unverify.LogItem.SetOperation?.Language ?? botUserEntity?.Language ?? "cs",
                Roles = isForceRemove ?
                    [] :
                    [.. session.RolesToRemove.Select(o => new UnverifyLogRemoveRole { RoleId = o.Id })],
                Channels = isForceRemove ?
                    [] :
                    [.. session.ChannelsToRemove.Select(o => new UnverifyLogRemoveChannel{
                        AllowValue = o.Item2.AllowValue,
                        ChannelId = o.Item1.Id,
                        DenyValue = o.Item2.DenyValue
                    })]
            }
        };

        await ContextHelper.DbContext.AddAsync(logItem, CancellationToken);
        await ContextHelper.SaveChangesAsync(CancellationToken);
    }

    private static List<object> CreateNotifications(UnverifySession session, ActiveUnverify unverify, bool isAutoRemove, bool isForceRemove)
    {
        var result = new List<object>();
        if (isAutoRemove)
            return result;

        if (!isForceRemove)
            result.Add(new UnverifyModifyPayload(unverify.LogItem.LogNumber, DateTime.UtcNow));

        result.Add(CreateUserNotification(session));
        return result;
    }

    private static ApiResult CreateSuccessResponse(UnverifySession session)
    {
        return ApiResult.Ok(
            new RemoveUnverifyResponse(
                new LocalizedMessageContent("Unverify/Message/ManuallyRemoveToChannel", [session.TargetUser.GetDisplayName()]),
                session.RolesToRemove.Count,
                session.ChannelsToRemove.Count
            )
        );
    }

    private static DiscordSendMessagePayload CreateUserNotification(UnverifySession session)
    {
        var message = new DiscordSendMessagePayload(
            guildId: null,
            channelId: session.TargetUser.Id,
            new LocalizedMessageContent(
                "Unverify/Message/PrivateManuallyRemovedUnverify",
                [session.TargetUser.Guild.Name]
            ),
            attachments: [],
            "Unverify"
        );

        message.WithLocalization(locale: session.TargetUserEntity?.Language ?? "cs");
        return message;
    }

    private Task RecalculateMetricsAsync()
        => _rabbitPublisher.PublishAsync(new RecalculateMetricsMessage()).AsTask();
}
