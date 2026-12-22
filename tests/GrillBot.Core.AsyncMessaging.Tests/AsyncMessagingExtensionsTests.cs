using GrillBot.Core.AsyncMessaging.Options;
using GrillBot.Core.AsyncMessaging.Topology;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.RabbitMQ.Internal;
using Wolverine.Runtime;

namespace GrillBot.Core.AsyncMessaging.Tests;

/// <summary>
/// Checks the settings that keep messages from being lost. They are only configured here, the
/// host is never started, so no broker is needed.
/// </summary>
[TestClass]
public class AsyncMessagingExtensionsTests
{
    private static IHost BuildHost(string queueName, int lanes = 1, string environment = "Production", bool durable = false, string connectionString = "Host=localhost")
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AsyncMessaging:QueueName"] = queueName,
            ["AsyncMessaging:Lanes"] = lanes.ToString(),
            ["AsyncMessaging:Durable"] = durable.ToString(),
            ["AsyncMessaging:RetryCooldowns:0"] = "00:00:02",
            ["AsyncMessaging:RetryCooldowns:1"] = "00:00:07",
            ["ConnectionStrings:Default"] = connectionString,
            ["RabbitMQ:Hostname"] = "localhost",
            ["RabbitMQ:Username"] = "guest",
            ["RabbitMQ:Password"] = "guest"
        });

        builder.UseAsyncMessaging(typeof(AsyncMessagingExtensionsTests).Assembly);
        return builder.Build();
    }

    [TestMethod]
    public void EveryApplicationDeclaresTheWholeTopology()
    {
        using var host = BuildHost(Queues.PointsService);
        var transport = host.Services.GetRequiredService<WolverineOptions>().Transports.GetOrCreate<RabbitMqTransport>();

        var missing = MessageTopology.Routes
            .Where(route => !transport.Queues[route.Queue].Bindings()
                .Any(o => o.ExchangeName == route.Exchange && o.BindingKey == route.RoutingKey))
            .Select(route => $"{route.Exchange}/{route.RoutingKey} -> {route.Queue}")
            .ToList();

        Assert.IsEmpty(missing, $"Bindings not declared by a publisher: {string.Join(", ", missing)}");
    }

    [TestMethod]
    public void ApplicationListensOnlyToItsOwnQueue()
    {
        using var host = BuildHost(Queues.PointsService);
        var transport = host.Services.GetRequiredService<WolverineOptions>().Transports.GetOrCreate<RabbitMqTransport>();

        var listening = MessageTopology.Routes
            .Select(o => o.Queue)
            .Distinct()
            .Where(o => transport.Queues[o].IsListener)
            .ToList();

        Assert.AreSequenceEqual([Queues.PointsService], listening);
    }

    [TestMethod]
    public void HostLeavesRoomForRunningHandlers()
    {
        using var host = BuildHost(Queues.PointsService);
        var drain = host.Services.GetRequiredService<WolverineOptions>().Durability.DrainTimeout;
        var shutdown = host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout;

        Assert.AreEqual(AsyncMessagingExtensions.DrainTimeout, drain);
        Assert.AreEqual(AsyncMessagingExtensions.ShutdownTimeout, shutdown);
        Assert.IsGreaterThan(drain, shutdown);
    }

    [TestMethod]
    [DataRow(1, false, "Production", EndpointMode.Inline, null)]
    [DataRow(3, false, "Production", EndpointMode.NativeAck, PartitionSlots.Three)]
    [DataRow(3, false, "Development", EndpointMode.Inline, null)]
    [DataRow(1, true, "Production", EndpointMode.Durable, null)]
    [DataRow(3, true, "Production", EndpointMode.Durable, PartitionSlots.Three)]
    [DataRow(3, true, "Development", EndpointMode.Durable, null)]
    public void LanesAndDurabilityDecideHowTheQueueIsProcessed(int lanes, bool durable, string environment, EndpointMode mode, PartitionSlots? slots)
    {
        using var host = BuildHost(Queues.PointsService, lanes, environment, durable);
        var runtime = host.Services.GetRequiredService<IWolverineRuntime>();
        var queue = runtime.Options.Transports.GetOrCreate<RabbitMqTransport>().Queues[Queues.PointsService];

        queue.Compile(runtime);

        Assert.AreEqual(mode, queue.Mode);
        Assert.AreEqual(slots, queue.GroupShardingSlotNumber);

        // An inline listener ignores this number; a durable one would otherwise run as many handlers as there are cores.
        if (durable && slots is null)
            Assert.AreEqual(1, queue.MaxDegreeOfParallelism);
    }

    [TestMethod]
    public void OnlyTheConfiguredRetryCooldownsApply()
    {
        using var host = BuildHost(Queues.PointsService);
        var options = host.Services.GetRequiredService<IOptions<AsyncMessagingOptions>>().Value;

        Assert.AreSequenceEqual([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(7)], options.RetryCooldowns);
    }

    [TestMethod]
    public void DurableWithoutADatabaseFails()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildHost(Queues.PointsService, durable: true, connectionString: ""));

        Assert.Contains("ConnectionStrings:Default", exception.Message);
    }
}
