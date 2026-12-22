namespace GrillBot.Core.AsyncMessaging.Options;

/// <summary>
/// The "AsyncMessaging" configuration section. Broker credentials are not here -
/// those stay in "RabbitMQ" (Hostname/Username/Password) where they have always been.
/// </summary>
public class AsyncMessagingOptions
{
    public const string SectionName = "AsyncMessaging";

    /// <summary>
    /// The main queue this application listens to. Must match the application's key in
    /// docker/deployables.json, which is also its image tag, Swarm service name and health path.
    /// It is used as Wolverine's ServiceName too, so the OpenTelemetry meter becomes
    /// "Wolverine:&lt;QueueName&gt;".
    /// </summary>
    public string QueueName { get; set; } = null!;

    /// <summary>
    /// How many messages may be handled at the same time: 1, 3, 5, 7 or 9 (Wolverine supports no other
    /// numbers). Messages of the same <see cref="Topology.MessageGroup"/> always share a lane, so they stay
    /// one by one. Development always uses 1, so that only one message is handled while debugging.
    /// </summary>
    public int Lanes { get; set; } = 1;

    /// <summary>
    /// How many unacknowledged messages the broker hands over in advance. Null keeps Wolverine's default.
    /// With several lanes and without <see cref="Durable"/> it must be higher than the number of messages one
    /// group can have waiting; otherwise that group fills it up and the other lanes get nothing. A durable
    /// application acknowledges a message as soon as it is stored, so waiting messages do not count.
    /// </summary>
    public ushort? PrefetchCount { get; set; }

    /// <summary>
    /// Settings of the application's queues from <see cref="Topology.Queues.Additional"/>, by queue name. A queue
    /// that is not here is still listened to, with one lane. Development does not use these queues at all.
    /// </summary>
    public Dictionary<string, AdditionalQueueOptions> AdditionalQueues { get; set; } = [];

    /// <summary>
    /// Keeps received and published messages in the application's own PostgreSQL database
    /// ("ConnectionStrings:Default", schema "wolverine") until they are handled or sent, so neither a crash
    /// nor a broker outage loses them, and a message delivered twice is handled once.
    /// <para>
    /// Before turning it off again, the "wolverine" incoming and outgoing tables must be empty: nothing
    /// reads them afterwards.
    /// </para>
    /// </summary>
    public bool Durable { get; set; }

    public TimeSpan DefaultExecutionTimeout { get; set; } = TimeSpan.FromHours(4);

    public TimeSpan DeadLetterQueueExpiration { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    /// Inline retry delays applied before a message is moved to the error queue. Required: a default here
    /// would not be replaced by the configured delays, .NET appends those to it.
    /// </summary>
    public TimeSpan[] RetryCooldowns { get; set; } = [];

    public bool PurgeOnStartup { get; set; }
}
