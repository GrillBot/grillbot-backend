using Wolverine;
using Wolverine.Runtime.Partitioning;

namespace GrillBot.Core.AsyncMessaging.Topology;

/// <summary>
/// Gives Wolverine the group key of a message from <see cref="MessageTopology.Routes"/>. Wolverine assigns
/// a message without a key to a random lane.
/// </summary>
internal sealed class MessageGroupingRule(IEnumerable<MessageRoute> routes) : IGroupingRule
{
    private readonly Dictionary<Type, MessageGroup> _groups = routes.ToDictionary(o => o.MessageType, o => o.Group);

    public bool TryFindIdentity(Envelope envelope, out string groupId)
    {
        var key = envelope.Message is { } message && _groups.TryGetValue(message.GetType(), out var group)
            ? group.KeyOf(message)
            : null;

        groupId = key ?? "";
        return key is not null;
    }
}
