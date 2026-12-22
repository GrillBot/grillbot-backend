using EmoteService.Core.Entity;
using EmoteService.Core.Entity.Suggestions;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Core.Managers.Performance;
using GrillBot.Contracts.Bot.Events.Messages;
using GrillBot.Contracts.Bot.Events.Messages.Embeds;
using GrillBot.Services.Common.Infrastructure.Api;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using Microsoft.EntityFrameworkCore;

namespace EmoteService.Actions.EmoteSuggestions;

public class FinishSuggestionVotesAction(
    ICounterManager counterManager,
    EmoteServiceContext dbContext,
    MessageOutbox<EmoteServiceContext> _outbox
) : ApiAction<EmoteServiceContext>(counterManager, dbContext)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        var suggestionsQuery = DbContext.EmoteSuggestions
            .Include(o => o.VoteSession).ThenInclude(o => o!.UserVotes)
            .Where(o =>
                o.VoteSession != null &&
                o.VoteSession!.KilledAtUtc == null &&
                !o.VoteSession.IsClosed &&
                o.VoteSession.ExpectedVoteEndAtUtc <= DateTime.UtcNow
            );

        var suggestions = await ContextHelper.ReadEntitiesAsync(suggestionsQuery);
        if (suggestions.Count == 0)
            return ApiResult.Ok(0);

        var messages = new List<DiscordSendMessagePayload>();
        foreach (var group in suggestions.GroupBy(o => o.GuildId))
        {
            var message = await FinalizeAndCreateReport(group.Key, group);
            if (message is not null)
                messages.Add(message);
        }

        await _outbox.SaveAndPublishAsync(async () =>
        {
            await ContextHelper.SaveChangesAsync();
            return messages;
        });

        return ApiResult.Ok(suggestions.Count);
    }

    private async Task<DiscordSendMessagePayload?> FinalizeAndCreateReport(ulong guildId, IEnumerable<EmoteSuggestion> suggestions)
    {
        foreach (var suggestion in suggestions)
        {
            suggestion.VoteSession!.IsClosed = true;
        }

        var guild = await ContextHelper.ReadFirstOrDefaultEntityAsync<Core.Entity.Guild>(o => o.GuildId == guildId && o.SuggestionChannelId != 0);
        if (guild is null)
            return null;

        var reportEmbed = new DiscordMessageEmbed(
            url: null,
            title: "SuggestionModule/VoteReport/Title",
            description: null,
            author: new DiscordMessageEmbedAuthor
            {
                IconUrl = "Bot.AvatarUrl",
                Name = "Bot.DisplayName"
            },
            color: Discord.Color.Blue.RawValue,
            footer: null,
            imageUrl: null,
            thumbnailUrl: null,
            fields: suggestions.Select(o => new DiscordMessageEmbedField(
                name: o.Name,
                value: $"**ID**: {o.Id}\n👍: {o.VoteSession!.UpVotes()}\n👎: {o.VoteSession.DownVotes()}",
                isInline: false
            )),
            timestamp: null,
            useCurrentTimestamp: true
        );

        var message = new DiscordSendMessagePayload(
            guild.GuildId,
            guild.SuggestionChannelId,
            null,
            [],
            "Emote",
            embed: reportEmbed
        );

        message.WithLocalization(locale: "cs-CZ");
        return message;
    }
}
