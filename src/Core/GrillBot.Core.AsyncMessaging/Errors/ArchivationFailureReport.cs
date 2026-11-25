using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.AuditLog.Events;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Core.Extensions;

namespace GrillBot.Core.AsyncMessaging.Errors;

/// <summary>
/// Turns a message of an archivation run that exhausted its retries into a failed
/// <see cref="LogType.Archivation"/> audit log record, so a broken run is visible next to the finished ones.
/// </summary>
public static class ArchivationFailureReport
{
    private const int MaxExceptionLength = 4000;

    /// <summary>
    /// Creates the failed Archivation record for an archivation message, or returns null for any other message.
    /// </summary>
    public static CreateItemsMessage? TryCreate(object? message, Exception exception)
    {
        var failure = Describe(message);
        if (failure is null)
            return null;

        var (processName, sequence, recordsCount) = failure.Value;
        var details = $"Failed message: {message!.GetType().Name} (run {sequence?.ToString() ?? "unknown"})"
            + Environment.NewLine + Environment.NewLine
            + exception.ToString().Cut(MaxExceptionLength);

        return new CreateItemsMessage(new LogRequest(LogType.Archivation, DateTime.UtcNow)
        {
            Archivation = new ArchivationRequest
            {
                ProcessName = processName,
                Failed = true,
                TotalRecordsCount = recordsCount,
                Details = details
            }
        });
    }

    private static (string ProcessName, int? Sequence, int RecordsCount)? Describe(object? message) => message switch
    {
        StartAuditLogArchivationCommand command => (ArchivationProcessNames.AuditLog, command.Sequence, 0),
        AuditLogArchiveDataPreparedEvent prepared => (ArchivationProcessNames.AuditLog, prepared.Sequence, prepared.ItemsCount),
        DeleteAuditLogRecordsCommand delete => (ArchivationProcessNames.AuditLog, delete.ContinueArchivationSequence, delete.Ids.Count),
        StartUnverifyLogArchivationCommand command => (ArchivationProcessNames.Unverify, command.Sequence, 0),
        UnverifyLogArchiveDataPreparedEvent prepared => (ArchivationProcessNames.Unverify, prepared.Sequence, prepared.ItemsCount),
        DeleteUnverifyLogRecordsCommand delete => (ArchivationProcessNames.Unverify, delete.ContinueArchivationSequence, delete.Ids.Count),
        _ => null
    };
}
