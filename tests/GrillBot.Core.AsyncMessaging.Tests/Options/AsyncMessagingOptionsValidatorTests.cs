using GrillBot.Core.AsyncMessaging.Options;
using GrillBot.Core.AsyncMessaging.Topology;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GrillBot.Core.AsyncMessaging.Tests.Options;

[TestClass]
public class AsyncMessagingOptionsValidatorTests
{
    private static AsyncMessagingOptions ValidOptions() => new()
    {
        QueueName = Queues.PointsService,
        Lanes = 1,
        DefaultExecutionTimeout = TimeSpan.FromHours(4),
        DeadLetterQueueExpiration = TimeSpan.FromDays(14),
        RetryCooldowns = [TimeSpan.FromSeconds(1)]
    };

    private static ValidateOptionsResult Validate(Action<AsyncMessagingOptions> mutate)
    {
        var options = ValidOptions();
        mutate(options);

        return new AsyncMessagingOptionsValidator().Validate(Microsoft.Extensions.Options.Options.DefaultName, options);
    }

    [TestMethod]
    public void ShippedDefaultsAreValid()
    {
        Assert.IsTrue(Validate(_ => { }).Succeeded);
    }

    [TestMethod]
    public void EveryDeployableQueueIsAccepted()
    {
        foreach (var queue in Queues.All)
            Assert.IsTrue(Validate(o => o.QueueName = queue).Succeeded, queue);
    }

    [TestMethod]
    public void EmptyQueueNameFails()
    {
        var result = Validate(o => o.QueueName = "");

        Assert.IsTrue(result.Failed);
        StringAssert.Contains(result.FailureMessage!, "AsyncMessaging:QueueName");
    }

    [TestMethod]
    public void UnknownQueueNameFails()
    {
        var result = Validate(o => o.QueueName = "not_a_deployable");

        Assert.IsTrue(result.Failed);
        StringAssert.Contains(result.FailureMessage!, "docker/deployables.json");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(9)]
    public void SupportedLaneCountIsAccepted(int lanes)
    {
        Assert.IsTrue(Validate(o => o.Lanes = lanes).Succeeded);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(11)]
    public void UnsupportedLaneCountFails(int lanes)
    {
        Assert.IsTrue(Validate(o => o.Lanes = lanes).Failed);
    }

    [TestMethod]
    public void PrefetchLowerThanLaneCountFails()
    {
        Assert.IsTrue(Validate(o => o.PrefetchCount = 0).Failed);
        Assert.IsTrue(Validate(o => (o.Lanes, o.PrefetchCount) = (5, 4)).Failed);
        Assert.IsTrue(Validate(o => (o.Lanes, o.PrefetchCount) = (5, 5)).Succeeded);
    }

    [TestMethod]
    public void NonPositiveTimeoutsFail()
    {
        Assert.IsTrue(Validate(o => o.DefaultExecutionTimeout = TimeSpan.Zero).Failed);
        Assert.IsTrue(Validate(o => o.DeadLetterQueueExpiration = TimeSpan.Zero).Failed);
    }

    [TestMethod]
    [DataRow(Queues.Bot, Queues.BotDiscord, 3, true)]
    [DataRow(Queues.Bot, Queues.BotDiscord, 2, false)]
    [DataRow(Queues.Bot, "bot_unknown", 1, false)]
    [DataRow(Queues.PointsService, Queues.BotDiscord, 1, false)]
    public void AdditionalQueueMustBelongToTheApplication(string application, string queue, int lanes, bool valid)
    {
        var result = Validate(o =>
        {
            o.QueueName = application;
            o.AdditionalQueues = new() { [queue] = new() { Lanes = lanes } };
        });

        Assert.AreEqual(valid, result.Succeeded);
        if (!valid)
            Assert.Contains($"AsyncMessaging:AdditionalQueues:{queue}", result.FailureMessage!);
    }

    [TestMethod]
    public void EmptyRetryCooldownsFail()
    {
        Assert.IsTrue(Validate(o => o.RetryCooldowns = []).Failed);
    }

    [TestMethod]
    public void NegativeRetryCooldownFails()
    {
        Assert.IsTrue(Validate(o => o.RetryCooldowns = [TimeSpan.FromSeconds(-1)]).Failed);
    }

    [TestMethod]
    public void EveryBrokenValueIsReportedTogether()
    {
        var result = Validate(o =>
        {
            o.QueueName = "";
            o.Lanes = 0;
            o.RetryCooldowns = [];
        });

        Assert.IsTrue(result.Failed);
        Assert.AreEqual(3, result.Failures!.Count());
    }
}
