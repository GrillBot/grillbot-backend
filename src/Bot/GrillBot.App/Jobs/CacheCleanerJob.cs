using GrillBot.App.Infrastructure.Jobs;
using GrillBot.App.Jobs.Abstractions;
using GrillBot.Common.Extensions.Discord;
using GrillBot.Common.Managers.Cooldown;
using GrillBot.Contracts.Invite.Events;
using GrillBot.Core.AsyncMessaging.Extensions;
using Quartz;
using StackExchange.Redis;
using Wolverine;

namespace GrillBot.App.Jobs;

[DisallowConcurrentExecution]
[DisallowUninitialized]
public class CacheCleanerJob(
    IServiceProvider serviceProvider,
    CooldownManager _cooldownManager,
    IServer _redisServer,
    IMessageBus _rabbitPublisher
) : CleanerJobBase(serviceProvider)
{
    protected override async Task RunAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var reportFields = new List<string>();
        await ClearExpiredCooldownsAsync(reportFields, cancellationToken);
        await InitializeInvitesIfPossibleAsync(reportFields, cancellationToken);

        context.Result = FormatReportFromFields(reportFields);
    }

    private async Task ClearExpiredCooldownsAsync(List<string> report, CancellationToken cancellationToken)
    {
        var cleared = 0;
        var users = 0;

        foreach (var type in Enum.GetValues<CooldownType>())
        {
            await foreach (var user in DiscordClient.GetAllUsersAsync().WithCancellation(cancellationToken))
            {
                if (await _cooldownManager.RemoveCooldownIfExpired(user.Id.ToString(), type))
                    cleared++;
                users++;
            }
        }

        if (cleared > 0)
            report.Add($"ExpiredCooldowns: (Cleared: {cleared}, Users: {users})");
    }

    private async Task InitializeInvitesIfPossibleAsync(List<string> report, CancellationToken cancellationToken)
    {
        var guilds = await DiscordClient.GetGuildsAsync(options: new() { CancelToken = cancellationToken });
        var payloads = new List<SynchronizeGuildInvitesPayload>();

        foreach (var guild in guilds)
        {
            var invites = await guild.GetInvitesAsync(new() { CancelToken = cancellationToken });
            if (invites.Count == 0)
                continue;

            var keyExists = await KeyExistsAsync($"InviteMetadata-{guild.Id}-*");
            if (keyExists)
                continue;

            report.Add($"InviteInitialization: (GuildId: {guild.Id})");
            payloads.Add(new SynchronizeGuildInvitesPayload(guild.Id.ToString(), false));
        }

        if (payloads.Count > 0)
            await _rabbitPublisher.PublishAllAsync(payloads);
    }

    private async Task<bool> KeyExistsAsync(string pattern)
    {
        await foreach (var _ in _redisServer.KeysAsync(pattern: pattern, pageSize: 1))
            return true;
        return false;
    }
}
