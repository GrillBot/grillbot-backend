using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.AuditLog.Events;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Core.AsyncMessaging.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GrillBot.Core.AsyncMessaging.Tests.Errors;

[TestClass]
public class ArchivationFailureReportTests
{
    private static readonly Exception Error = new InvalidOperationException("Archive storage is unavailable.");

    public static IEnumerable<object[]> ArchivationMessages =>
    [
        [new StartAuditLogArchivationCommand { Sequence = 2 }, ArchivationProcessNames.AuditLog, 0],
        [new AuditLogArchiveDataPreparedEvent { Sequence = 2, ItemsCount = 15 }, ArchivationProcessNames.AuditLog, 15],
        [new DeleteAuditLogRecordsCommand([Guid.NewGuid(), Guid.NewGuid()]) { ContinueArchivationSequence = 2 }, ArchivationProcessNames.AuditLog, 2],
        [new StartUnverifyLogArchivationCommand { Sequence = 2 }, ArchivationProcessNames.Unverify, 0],
        [new UnverifyLogArchiveDataPreparedEvent { Sequence = 2, ItemsCount = 7 }, ArchivationProcessNames.Unverify, 7],
        [new DeleteUnverifyLogRecordsCommand(Guid.NewGuid()) { ContinueArchivationSequence = 2 }, ArchivationProcessNames.Unverify, 1]
    ];

    [TestMethod]
    [DynamicData(nameof(ArchivationMessages))]
    public void ArchivationMessage_CreatesFailedRecord(object message, string processName, int recordsCount)
    {
        var report = ArchivationFailureReport.TryCreate(message, Error);

        Assert.IsNotNull(report);
        var request = report.Items.Single();
        Assert.AreEqual(LogType.Archivation, request.Type);

        var archivation = request.Archivation;
        Assert.IsNotNull(archivation);
        Assert.IsTrue(archivation.Failed);
        Assert.AreEqual(processName, archivation.ProcessName);
        Assert.AreEqual(recordsCount, archivation.TotalRecordsCount);
        StringAssert.Contains(archivation.Details, message.GetType().Name);
        StringAssert.Contains(archivation.Details, "(run 2)");
        StringAssert.Contains(archivation.Details, Error.Message);
    }

    [TestMethod]
    public void DeleteWithoutSequence_ReportsUnknownRun()
    {
        var report = ArchivationFailureReport.TryCreate(new DeleteAuditLogRecordsCommand([Guid.NewGuid()]), Error);

        Assert.IsNotNull(report);
        StringAssert.Contains(report.Items.Single().Archivation!.Details, "(run unknown)");
    }

    [TestMethod]
    public void LongException_IsCut()
    {
        var report = ArchivationFailureReport.TryCreate(new StartAuditLogArchivationCommand(), new InvalidOperationException(new string('x', 10_000)));

        Assert.IsNotNull(report);
        Assert.IsLessThan(4200, report.Items.Single().Archivation!.Details!.Length);
    }

    [TestMethod]
    public void OtherMessage_ReturnsNull()
        => Assert.IsNull(ArchivationFailureReport.TryCreate(new { Name = "Other" }, Error));

    [TestMethod]
    public void NullMessage_ReturnsNull()
        => Assert.IsNull(ArchivationFailureReport.TryCreate(null, Error));
}
