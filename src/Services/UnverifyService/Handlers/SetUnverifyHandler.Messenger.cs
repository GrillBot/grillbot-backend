using Discord;
using UnverifyService.Models;
using GrillBot.Core.Extensions;
using GrillBot.Core.Extensions.Discord;
using GrillBot.Core.Infrastructure.Auth;
using GrillBot.Contracts.Bot;
using GrillBot.Contracts.Bot.Events.Messages;
using Microsoft.EntityFrameworkCore;
using GrillBot.Contracts.Unverify;
using GrillBot.Contracts.Unverify.Events;
using UnverifyService.Core.Entity.Logs;

namespace UnverifyService.Handlers;

public partial class SetUnverifyHandler
{
    private async Task<IReadOnlyCollection<object>> CreateNotificationsAsync(
        UnverifySession session,
        UnverifyLogItem logItem,
        SetUnverifyMessage message,
        ICurrentUserProvider currentUser,
        CancellationToken cancellationToken
    )
    {
        var result = new List<object>
        {
            CreateDirectMessage(session),
            await CreateChannelMessageAsync(session, message, currentUser, cancellationToken),
            new RecalculateMetricsMessage()
        };

        if (!session.IsSelfUnverify)
            result.Add(CreateInfraction(session, logItem, currentUser));

        return result;
    }

    private static DiscordSendMessagePayload CreateDirectMessage(UnverifySession session)
    {
        var localizationArgs = new List<string>
        {
            session.TargetUser.Guild.Name,
            $"DateTime:{session.EndAtUtc:o}"
        };

        string localizationKey;
        if (session.IsSelfUnverify)
        {
            localizationKey = "Unverify/Message/PrivateUnverifyWithoutReason";
        }
        else
        {
            localizationKey = "Unverify/Message/PrivateUnverifyWithReason";
            localizationArgs.Add(session.Reason ?? "");
        }

        var discordMessage = new DiscordSendMessagePayload(
            guildId: null,
            channelId: session.TargetUser.Id,
            content: new(localizationKey, [.. localizationArgs]),
            attachments: [],
            serviceId: "Unverify"
        );

        discordMessage.WithLocalization(locale: session.TargetUserEntity?.Language ?? "en-US");
        return discordMessage;
    }

    private async Task<DiscordSendMessagePayload> CreateChannelMessageAsync(UnverifySession session, SetUnverifyMessage message, ICurrentUserProvider currentUser, CancellationToken cancellationToken = default)
    {
        var localizationArgs = new List<string>
        {
            session.TargetUser.GetDisplayName(),
            $"DateTime:{session.EndAtUtc:o}"
        };

        string localizationKey;
        if (session.IsSelfUnverify)
        {
            localizationKey = "Unverify/Message/UnverifyToChannelWithoutReason";
        }
        else
        {
            localizationKey = "Unverify/Message/UnverifyToChannelWithReason";
            localizationArgs.Add(session.Reason ?? "");
        }

        var discordMessage = new DiscordSendMessagePayload(
            guildId: message.Request.GuildId,
            channelId: message.Request.ChannelId,
            content: new LocalizedMessageContent(localizationKey, [.. localizationArgs]),
            attachments: [],
            serviceId: "Unverify",
            reference: new(message.Request.MessageId, message.Request.ChannelId, message.Request.GuildId, false, MessageReferenceType.Default)
        );

        var currentUserId = currentUser.Id.ToUlong();
        var localeQuery = DbContext.Users.AsNoTracking().Where(o => o.Id == currentUserId).Select(o => o.Language ?? "en-US");
        var currentUserLocale = (await ContextHelper.ReadFirstOrDefaultEntityAsync(localeQuery, cancellationToken)) ?? "en-US";

        discordMessage.WithLocalization(locale: currentUserLocale);
        return discordMessage;
    }
}
