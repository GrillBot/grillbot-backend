using GrillBot.App.Helpers;
using GrillBot.App.Infrastructure.Jobs;
using GrillBot.Contracts.Bot.Events.Messages;
using GrillBot.Core.Services.Common.Executor;
using Quartz;
using UserManagementService;
using Wolverine;

namespace GrillBot.App.Jobs;

[DisallowConcurrentExecution]
[DisallowUninitialized]
[RequireAuthentication]
public class BirthdayCronJob(
    IConfiguration _configuration,
    IServiceClientExecutor<IUserManagementServiceClient> _userManagementClient,
    BirthdayMessageHelper _messageHelper,
    IMessageBus _messageBus,
    IServiceProvider serviceProvider
) : Job(serviceProvider)
{
    protected override async Task RunAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var users = await _userManagementClient.ExecuteRequestAsync(
            async (client, ctx) => await client.GetTodayBirthdaysAsync(ctx.AuthorizationToken, ctx.CancellationToken),
            cancellationToken
        );

        // The result goes to the audit log, so it only says how many users have a birthday, never who.
        context.Result = $"Users with birthday today: {users.Count}";
        if (users.Count == 0)
            return;

        var notifications = _configuration.GetSection("Birthday:Notifications");
        var message = new DiscordSendMessagePayload(
            notifications.GetValue<ulong>("GuildId"),
            notifications.GetValue<ulong>("ChannelId"),
            _messageHelper.Format(users, "cs"),
            [],
            "GrillBot",
            new DiscordMessageAllowedMentions { AllowedTypes = AllowedMentionTypes.None }
        );

        await _messageBus.PublishAsync(message);
    }
}
