using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.AuditLog.Events.Create;
using PointsService.Core.Entity;
using GrillBot.Contracts.Points.Events;

namespace PointsService.Handlers.Abstractions;

public abstract class CreateTransactionBaseEventHandler<TPayload>(
    PointsServiceContext dbContext,
    IServiceProvider serviceProvider
) : BasePointsEvent(dbContext, serviceProvider) where TPayload : CreateTransactionBasePayload
{
    protected async Task<bool> ValidationFailedAsync(TPayload payload, string? channelId, string message, bool suppressAudit = false)
    {
        // The users and the channel prepared for the transaction must not be stored without it.
        DbContext.ChangeTracker.Clear();

        if (Logger.IsEnabled(LogLevel.Warning))
            Logger.LogWarning("{Message}", message);

        if (!suppressAudit)
            await WriteValidationErrorToLogAsync(payload, channelId, message);

        return false;
    }

    private Task WriteValidationErrorToLogAsync(TPayload payload, string? channelId, string message)
    {
        var logRequest = new LogRequest(LogType.Warning, DateTime.UtcNow, payload.GuildId, null, channelId)
        {
            LogMessage = new LogMessageRequest
            {
                Message = message,
                Source = GetType().Name,
                SourceAppName = "PointsService"
            }
        };

        return Publisher.PublishAsync(new CreateItemsMessage(logRequest)).AsTask();
    }

    protected async Task CommitTransactionAsync(Transaction transaction)
    {
        await DbContext.AddAsync(transaction);
        await ContextHelper.SaveChangesAsync();
    }
}
