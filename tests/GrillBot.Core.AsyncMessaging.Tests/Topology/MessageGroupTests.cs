using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Contracts.Remind.Events;
using GrillBot.Contracts.UserManagement.Commands;
using GrillBot.Contracts.UserManagement.Events;
using GrillBot.Core.AsyncMessaging.Topology;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GrillBot.Core.AsyncMessaging.Tests.Topology;

/// <summary>
/// Messages that change the same data must share a group, otherwise they race as soon as an
/// application gets more than one lane.
/// </summary>
[TestClass]
public class MessageGroupTests
{
    private static string? KeyOf(object message)
        => MessageTopology.Routes.Single(o => o.MessageType == message.GetType()).Group.KeyOf(message);

    [TestMethod]
    public void Routes_GroupIsWrittenForTheMessageOfTheRoute()
    {
        var wrong = MessageTopology.Routes
            .Where(o => o.Group.MessageType is not null && o.Group.MessageType != o.MessageType)
            .Select(o => o.MessageType.Name)
            .ToList();

        Assert.IsEmpty(wrong, $"Routes with a group of another message type: {string.Join(", ", wrong)}");
    }

    [TestMethod]
    public void BirthdayAndInfractionsOfOneUserShareAGroup()
    {
        var now = DateTime.UtcNow;
        var key = KeyOf(new SetBirthdayCommand(1, new DateOnly(2000, 1, 1)));

        Assert.IsNotNull(key);
        Assert.AreEqual(key, KeyOf(new RemoveBirthdayCommand(1)));
        Assert.AreEqual(key, KeyOf(new NicknameChangedMessage(5, 1, null, "New")));
        Assert.AreEqual(key, KeyOf(new TimeoutPayload(now, "", 5, 6, 1, now, 7)));
        Assert.AreNotEqual(key, KeyOf(new RemoveBirthdayCommand(2)));
    }

    [TestMethod]
    public void UnverifyAndItsChangeShareAGroup()
    {
        var now = DateTime.UtcNow;

        Assert.AreEqual(KeyOf(new UnverifyPayload(now, "", 5, 6, 1, now, 42)), KeyOf(new UnverifyModifyPayload(42, now)));
    }

    [TestMethod]
    public void MessagesOfOneReminderShareAGroup()
    {
        Assert.AreEqual(KeyOf(new SendRemindNotificationPayload(1, false)), KeyOf(new RemindMessageNotifyPayload(1, "2")));
        Assert.AreNotEqual(KeyOf(new SendRemindNotificationPayload(1, false)), KeyOf(new SendRemindNotificationPayload(2, false)));
    }

    [TestMethod]
    public void AuditLogItemsRunInParallel()
    {
        Assert.IsNull(KeyOf(new CreateItemsMessage([CreateItem(LogType.Info), CreateItem(LogType.Api)])));
    }

    /// <summary>
    /// These look up a Discord audit log entry that is not stored yet, so they must not overlap.
    /// </summary>
    [TestMethod]
    [DataRow(LogType.MemberRoleUpdated)]
    [DataRow(LogType.OverwriteCreated)]
    [DataRow(LogType.OverwriteDeleted)]
    [DataRow(LogType.OverwriteUpdated)]
    public void AuditLogItemsClaimingADiscordEntryShareAGroup(LogType type)
    {
        var key = KeyOf(new CreateItemsMessage(CreateItem(LogType.MemberRoleUpdated)));

        Assert.IsNotNull(key);
        Assert.AreEqual(key, KeyOf(new CreateItemsMessage([CreateItem(LogType.Info), CreateItem(type)])));
    }

    private static LogRequest CreateItem(LogType type) => new(type, DateTime.UtcNow);
}
