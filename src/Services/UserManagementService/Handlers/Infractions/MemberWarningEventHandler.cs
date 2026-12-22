using Discord;
using GrillBot.Core.Infrastructure.Auth;
using GrillBot.Contracts.Bot.Events.Messages;
using GrillBot.Contracts.Bot.Events.Messages.Embeds;
using GrillBot.Services.Common.Discord;
using UserManagementService.Core.Entity;
using UserManagementService.Core.Entity.Infractions;
using GrillBot.Contracts.UserManagement.Events;

namespace UserManagementService.Handlers.Infractions;

public class MemberWarningEventHandler(
    UserManagementContext dbContext,
    IServiceProvider serviceProvider,
    DiscordManager _discordManager
) : BaseInfractionHandler(dbContext, serviceProvider)
{
    public async Task HandleAsync(MemberWarningPayload message, CancellationToken cancellationToken)
    {
        var entity = new WarningInfraction
        {
            CreatedAtUtc = message.CreatedAtUtc.ToUniversalTime(),
            GuildId = message.GuildId,
            ModeratorId = message.ModeratorId,
            Reason = message.Reason,
            UserId = message.TargetUserId
        };

        await SaveEntityAsync(entity);

        if (message.SendDmNotification)
            await SendNotificationToUserAsync(entity);
    }

    private async Task SendNotificationToUserAsync(WarningInfraction item)
    {
        const string prefix = "UserModule/CreateWarning/Notification/";
        var guild = await _discordManager.GetGuildAsync(item.GuildId);

        var embed = new DiscordMessageEmbed(
            null,
            prefix + "Title",
            null,
            null,
            Color.Red.RawValue,
            null,
            null,
            null,
            [
                new DiscordMessageEmbedField(prefix + "Server", guild?.Name ?? prefix + "UnknownServer", true),
                new DiscordMessageEmbedField(prefix + "Reason", item.Reason, false)
            ],
            null,
            true
        );

        // No locale here: this service doesn't know the user's language, so the bot fills in
        // the recipient's stored language when it delivers the direct message.
        var message = new DiscordSendMessagePayload(null, item.UserId, null, [], "UserManagement", null, null, embed);
        message.WithLocalization();

        await Publisher.PublishAsync(message);
    }
}
