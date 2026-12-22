using GrillBot.Core.AsyncMessaging.Errors;
using GrillBot.Core.AsyncMessaging.HealthChecks;
using GrillBot.Core.AsyncMessaging.Options;
using GrillBot.Core.AsyncMessaging.Topology;
using GrillBot.Core.Configuration;
using JasperFx.CodeGeneration.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Reflection;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;
using Wolverine.RabbitMQ;

namespace GrillBot.Core.AsyncMessaging;

public static class AsyncMessagingExtensions
{
    /// <summary>
    /// How long Wolverine waits on shutdown for running handlers to finish. A handler that does
    /// not make it stays unacknowledged, so the broker delivers its message again.
    /// </summary>
    public static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the whole host may take to stop. It must leave room for <see cref="DrainTimeout"/>
    /// plus everything else that stops, and must itself be shorter than the stop_grace_period of
    /// the Swarm stack (60 s) - past that the container is killed.
    /// </summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Schema of the inbox and outbox tables. Wolverine creates and updates them itself at startup; they
    /// are not part of any EF Core migration.
    /// </summary>
    public const string DurabilitySchema = "wolverine";

    /// <summary>
    /// How long a handled message is remembered, so that its second delivery is recognised and skipped.
    /// It covers a publisher that crashed after sending and sends again once it is back.
    /// </summary>
    public static readonly TimeSpan HandledMessageRetention = TimeSpan.FromHours(1);

    /// <summary>
    /// Configures Wolverine over RabbitMQ for one application: it can publish every message in
    /// <see cref="MessageTopology"/> and it listens to the queue named in the "AsyncMessaging"
    /// section, plus the ones it owns in <see cref="Queues.Additional"/>.
    ///
    /// Broker credentials keep coming from the "RabbitMQ" section - only the Wolverine tuning
    /// is new configuration.
    /// </summary>
    /// <param name="runningAssembly">
    /// The assembly Wolverine scans for handlers. Must be the running application, never this
    /// shared package.
    /// </param>
    /// <param name="configureWolverine">
    /// Applied after the topology and before the error policies, for anything a single
    /// application needs on top.
    /// </param>
    /// <param name="configureQueue">
    /// Applied to each queue this application listens to. Must not change the arguments the queue is
    /// declared with: every other application declares the same queue without this callback, and
    /// the broker refuses a declaration that differs.
    /// </param>
    public static IHostApplicationBuilder UseAsyncMessaging(
        this IHostApplicationBuilder builder,
        Assembly runningAssembly,
        Action<WolverineOptions>? configureWolverine = null,
        Action<IRabbitMqQueue>? configureQueue = null
    )
    {
        builder.Services.AddMessagingConfigurationValidation(builder.Configuration);
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = ShutdownTimeout);

        builder.UseWolverine(opts =>
            Configure(opts, builder.Configuration, builder.Environment, runningAssembly, configureWolverine, configureQueue));

        builder.Services.AddAsyncMessagingHealthCheck();
        return builder;
    }

    /// <summary>
    /// The same configuration for hosts that are still built the Startup way and only reach
    /// the service collection.
    /// </summary>
    /// <inheritdoc cref="UseAsyncMessaging(IHostApplicationBuilder, Assembly, Action{WolverineOptions}, Action{IRabbitMqQueue})" />
    public static IServiceCollection AddAsyncMessaging(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment,
        Assembly runningAssembly,
        Action<WolverineOptions>? configureWolverine = null,
        Action<IRabbitMqQueue>? configureQueue = null
    )
    {
        services.AddMessagingConfigurationValidation(configuration);
        services.Configure<HostOptions>(o => o.ShutdownTimeout = ShutdownTimeout);

        services.AddWolverine(opts =>
            Configure(opts, configuration, environment, runningAssembly, configureWolverine, configureQueue));

        return services.AddAsyncMessagingHealthCheck();
    }

    /// <summary>
    /// Registers the broker health check under the same "RabbitMQ" name the old messaging
    /// layer used, so existing health dashboards keep working.
    /// </summary>
    public static IServiceCollection AddAsyncMessagingHealthCheck(this IServiceCollection services)
    {
        services
            .AddHealthChecks()
            .AddCheck<AsyncMessagingHealthCheck>("RabbitMQ");

        return services;
    }

    private static void Configure(
        WolverineOptions opts,
        IConfiguration configuration,
        IHostEnvironment environment,
        Assembly runningAssembly,
        Action<WolverineOptions>? configureWolverine,
        Action<IRabbitMqQueue>? configureQueue
    )
    {
        var options = ReadOptions(configuration);

        // Also the suffix of the OpenTelemetry meter, which is named "Wolverine:<ServiceName>".
        opts.ServiceName = options.QueueName;
        opts.Discovery.IncludeAssembly(runningAssembly);

        opts
            .UseRabbitMq(rabbit =>
            {
                rabbit.HostName = configuration["RabbitMQ:Hostname"]!;
                rabbit.UserName = configuration["RabbitMQ:Username"]!;
                rabbit.Password = configuration["RabbitMQ:Password"]!;
            })
            .AutoProvision()
            .EnableEnhancedDeadLettering()
            // A publish completes only once the broker has confirmed it took the message. Without
            // this a message lost on the way to the broker is reported as sent.
            .ConfigureChannelCreation(channel =>
            {
                channel.PublisherConfirmationsEnabled = true;
                channel.PublisherConfirmationTrackingEnabled = true;
            })
            .EnableWolverineControlQueues();

        opts.Durability.DeadLetterQueueExpirationEnabled = true;
        opts.Durability.DeadLetterQueueExpiration = options.DeadLetterQueueExpiration;
        opts.Durability.Mode = environment.IsDevelopment() ? DurabilityMode.Solo : DurabilityMode.Balanced;
        opts.Durability.DrainTimeout = DrainTimeout;
        opts.DefaultExecutionTimeout = options.DefaultExecutionTimeout;

        opts.UseRuntimeCompilation();
        opts.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;

        MessageTopology.ApplyGrouping(opts);
        MessageTopology.ApplyPublishing(opts);

        if (options.Durable)
            PersistMessages(opts, configuration);

        // Development handles one message at a time, so that it can be debugged.
        var allowParallel = !environment.IsDevelopment();

        ListenToQueue(opts, options, options.QueueName, allowParallel ? options.Lanes : 1, options.PrefetchCount, configureQueue);

        if (allowParallel)
        {
            foreach (var queueName in Queues.Additional.Where(o => o.Value == options.QueueName).Select(o => o.Key))
            {
                var queueOptions = options.AdditionalQueues.GetValueOrDefault(queueName) ?? new AdditionalQueueOptions();
                ListenToQueue(opts, options, queueName, queueOptions.Lanes, queueOptions.PrefetchCount, configureQueue);
            }
        }

        MessageTopology.ApplyBindings(opts, useAdditionalQueues: allowParallel);

        configureWolverine?.Invoke(opts);

        // A handler that asks to be retried gets the cooldowns but no error notification -
        // it already said the failure was expected.
        opts.OnException<TransientMessageException>()
            .RetryWithCooldown(options.RetryCooldowns);

        // The notification hangs on MoveToErrorQueue, not on RetryWithCooldown: an And() there runs on
        // every retry slot and never on the final failure, so it fires only once the retries are used up.
        opts.OnAnyException()
            .RetryWithCooldown(options.RetryCooldowns)
            .Then.MoveToErrorQueue()
            .And(WolverineErrorNotifier.NotifyAsync, "Discord Error Notification");
    }

    private static void ListenToQueue(
        WolverineOptions opts,
        AsyncMessagingOptions options,
        string queueName,
        int lanes,
        ushort? prefetchCount,
        Action<IRabbitMqQueue>? configureQueue
    )
    {
        var listener = opts
            .ListenToRabbitQueue(queueName, queue =>
            {
                configureQueue?.Invoke(queue);
                queue.PurgeOnStartup = options.PurgeOnStartup;
            });

        if (prefetchCount is not null)
            listener.PreFetchCount(prefetchCount.Value);

        var useLanes = lanes > 1;

        if (options.Durable)
        {
            // The message is acknowledged once it is stored. A durable listener is parallel by default.
            listener.UseDurableInbox();
            if (!useLanes)
                listener.Sequential();
        }
        else if (useLanes)
        {
            // Without lanes Wolverine's default inline mode stays: one message at a time. Lanes need a mode that
            // hands messages over to them; this one acknowledges a message only after its handler has finished,
            // so a crash loses nothing.
            listener.ProcessInParallelWithNativeAcks();
        }

        if (useLanes)
            listener.PartitionProcessingByGroupId((PartitionSlots)lanes);
    }

    private static void PersistMessages(WolverineOptions opts, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("\"AsyncMessaging:Durable\" needs the application's database, but \"ConnectionStrings:Default\" is empty.");

        opts.PersistMessagesWithPostgresql(connectionString, DurabilitySchema);
        opts.Policies.UseDurableOutboxOnAllSendingEndpoints();
        opts.Durability.KeepAfterMessageHandling = HandledMessageRetention;
    }

    /// <summary>
    /// Registers startup validation for the two sections messaging needs: its own
    /// "AsyncMessaging" tuning and the "RabbitMQ" broker credentials. Neither has a usable
    /// default - an empty hostname makes every publish and every consumer fail - so the host
    /// is stopped at startup rather than left running and silently disconnected.
    /// </summary>
    private static IServiceCollection AddMessagingConfigurationValidation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<AsyncMessagingOptions, AsyncMessagingOptionsValidator>(configuration, AsyncMessagingOptions.SectionName);
        services.AddValidatedOptions<RabbitMQOptions>(configuration, RabbitMQOptions.SectionName);

        return services;
    }

    /// <summary>
    /// Reads the section while Wolverine is being configured. That happens before the service
    /// provider exists, so <c>ValidateOnStart()</c> cannot have run yet and the same rules are
    /// applied here directly - through the same validator, so both paths report identically.
    /// </summary>
    private static AsyncMessagingOptions ReadOptions(IConfiguration configuration)
    {
        var section = configuration.GetSection(AsyncMessagingOptions.SectionName);
        if (!section.Exists())
            throw new InvalidOperationException($"Missing the \"{AsyncMessagingOptions.SectionName}\" configuration section.");

        var options = section.Get<AsyncMessagingOptions>()!;

        var result = new AsyncMessagingOptionsValidator().Validate(Microsoft.Extensions.Options.Options.DefaultName, options);
        if (result.Failed)
            throw new InvalidOperationException(string.Join(Environment.NewLine, result.Failures));

        return options;
    }
}
