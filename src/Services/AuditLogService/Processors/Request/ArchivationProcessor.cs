using AuditLogService.Core.Entity;
using AuditLogService.Processors.Request.Abstractions;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Core.Extensions;

namespace AuditLogService.Processors.Request;

public class ArchivationProcessor(IServiceProvider serviceProvider) : RequestProcessorBase(serviceProvider)
{
    public override Task ProcessAsync(LogItem entity, LogRequest request)
    {
        var archivation = request.Archivation;

        // A successful run that archived nothing is not worth a record; a failed one always is.
        if (archivation is null || string.IsNullOrEmpty(archivation.ProcessName) || (!archivation.Failed && archivation.TotalRecordsCount <= 0))
        {
            entity.CanCreate = false;
            return Task.CompletedTask;
        }

        entity.Archivation = new ArchivationLog
        {
            ProcessName = archivation.ProcessName.Cut(32, true)!,
            Failed = archivation.Failed,
            TotalRecordsCount = Math.Max(archivation.TotalRecordsCount, 0),
            JsonSize = Math.Max(archivation.JsonSize, 0),
            ArchiveSize = Math.Max(archivation.ArchiveSize, 0),
            Details = archivation.Details,
            DeletedFilesCount = archivation.DeletedFilesCount,
            DeletedFilesSize = archivation.DeletedFilesSize
        };

        return Task.CompletedTask;
    }
}
