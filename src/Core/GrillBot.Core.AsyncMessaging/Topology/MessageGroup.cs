namespace GrillBot.Core.AsyncMessaging.Topology;

/// <summary>
/// Says which messages of one queue must never be handled at the same time. Messages with the same
/// key are handled one by one in the order they arrived; different keys may run in parallel when the
/// application has more than one lane (<c>AsyncMessaging:Lanes</c>).
/// <para>
/// The key is scoped to the queue, not to the message type: two types that change the same data must
/// produce the same key.
/// </para>
/// </summary>
public sealed class MessageGroup
{
    /// <summary>
    /// One key for everything in the queue that is marked like this. The safe default for a new message.
    /// </summary>
    public static readonly MessageGroup Serial = SerialAs("serial");

    private readonly string? _name;
    private readonly Func<object, string?>? _selector;

    private MessageGroup(Type? messageType, string? name, Func<object, string?>? selector)
    {
        MessageType = messageType;
        _name = name;
        _selector = selector;
    }

    /// <summary>
    /// The type a key selector was written for, or null when the group does not look at the message.
    /// </summary>
    public Type? MessageType { get; }

    /// <summary>
    /// One key for all messages marked with the same name, independent of <see cref="Serial"/>.
    /// </summary>
    public static MessageGroup SerialAs(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new MessageGroup(null, name, null);
    }

    /// <summary>
    /// A key per value: messages about the same user, channel or record are handled one by one. Start the
    /// key with what it identifies ("user/1"), so that ids of different things do not mix. A message with
    /// a null key may run at the same time as any other one and in any order.
    /// </summary>
    public static MessageGroup By<TMessage>(Func<TMessage, string?> selector) where TMessage : class
        => new(typeof(TMessage), null, message => selector((TMessage)message));

    /// <summary>
    /// The key of the given message, or null when it may run in parallel with everything else.
    /// </summary>
    public string? KeyOf(object message) => _name ?? _selector?.Invoke(message);
}
