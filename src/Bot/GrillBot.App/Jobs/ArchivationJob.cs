using GrillBot.App.Infrastructure.Jobs;
using GrillBot.Contracts.AuditLog.Events;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Contracts.Unverify.Events;
using Quartz;
using Wolverine;

namespace GrillBot.App.Jobs;

/// <summary>
/// Starts archivation of the audit log and the unverify log. The services decide whether anything expired
/// and do the work asynchronously. The job writes a JobCompleted record when the run is requested;
/// each finished or failed run writes its own Archivation audit log record.
/// </summary>
[DisallowConcurrentExecution]
public class ArchivationJob(IServiceProvider serviceProvider) : Job(serviceProvider)
{
    protected override async Task RunAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var messageBus = ResolveService<IMessageBus>();

        await messageBus.PublishAsync(new StartAuditLogArchivationCommand());
        await messageBus.PublishAsync(new StartUnverifyLogArchivationCommand());

        context.Result = $"Requested archivation: {ArchivationProcessNames.AuditLog}, {ArchivationProcessNames.Unverify}";
    }
}
