using GrillBot.Core.AsyncMessaging.Topology;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wolverine;
using Wolverine.RabbitMQ.Internal;

namespace GrillBot.Core.AsyncMessaging.Tests;

/// <summary>
/// Checks the settings that keep messages from being lost. They are only configured here, the
/// host is never started, so no broker is needed.
/// </summary>
[TestClass]
public class AsyncMessagingExtensionsTests
{
    private static IHost BuildHost(string queueName)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AsyncMessaging:QueueName"] = queueName,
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
}
