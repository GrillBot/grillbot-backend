using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.AuditLog.Events.Create;
using EmoteService.Core.Entity;
using EmoteService.Extensions.QueryExtensions;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Core.Managers.Performance;
using GrillBot.Services.Common.Infrastructure.Api;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;


namespace EmoteService.Actions.Statistics;

public class DeleteStatisticsAction(
    ICounterManager counterManager,
    EmoteServiceContext dbContext,
    MessageOutbox<EmoteServiceContext> _outbox
) : ApiAction<EmoteServiceContext>(counterManager, dbContext)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        var guildId = (string)Parameters[0]!;
        var emote = Discord.Emote.Parse((string)Parameters[1]!);
        var userId = Parameters.ElementAtOrDefault(2) as string;

        var statisticsQuery = DbContext.EmoteUserStatItems
            .Where(o => o.GuildId == guildId)
            .WithEmoteQuery(emote);

        if (!string.IsNullOrEmpty(userId))
            statisticsQuery = statisticsQuery.Where(o => o.UserId == userId);

        var deletedRows = 0;
        await _outbox.SaveAndPublishAsync(async () =>
        {
            deletedRows = await ContextHelper.ExecuteBatchDeleteAsync(statisticsQuery);
            return deletedRows == 0 ? [] : [CreateAuditLogMessage(emote.ToString(), deletedRows, guildId, userId)];
        });

        return deletedRows == 0 ? ApiResult.NotFound() : ApiResult.Ok(deletedRows);
    }

    private CreateItemsMessage CreateAuditLogMessage(string emoteId, int deletedRows, string guildId, string? userId)
    {
        var logRequest = new LogRequest(LogType.Info, DateTime.UtcNow, guildId, CurrentUser.Id, null, null)
        {
            LogMessage = new LogMessageRequest
            {
                Message = $"Deleted emote statistics. Emote: {emoteId}. Deleted rows: {deletedRows}. UserId: {userId ?? "<null>"}",
                Source = nameof(DeleteStatisticsAction),
                SourceAppName = "EmoteService",
            }
        };

        return new CreateItemsMessage(logRequest);
    }
}
