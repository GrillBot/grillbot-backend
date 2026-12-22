namespace GrillBot.Core.AsyncMessaging.Options;

/// <summary>
/// Settings of one queue from <see cref="Topology.Queues.Additional"/>. They mean the same as those of the
/// application's main queue.
/// </summary>
public class AdditionalQueueOptions
{
    /// <inheritdoc cref="AsyncMessagingOptions.Lanes"/>
    public int Lanes { get; set; } = 1;

    /// <inheritdoc cref="AsyncMessagingOptions.PrefetchCount"/>
    public ushort? PrefetchCount { get; set; }
}
