namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

internal delegate Task EventDispatch(IServiceProvider scopedProvider, string payload, CancellationToken cancellationToken);

/// <summary>Maps an event name (routing key) to a strongly typed dispatch delegate. Built once at startup.</summary>
internal sealed class EventSubscriptionRegistry
{
    private readonly Dictionary<string, EventDispatch> _dispatchers = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> EventNames => _dispatchers.Keys;

    public void Add(string eventName, EventDispatch dispatch)
    {
        if (!_dispatchers.TryAdd(eventName, dispatch))
        {
            throw new InvalidOperationException($"A handler for '{eventName}' is already registered in this service.");
        }
    }

    public bool TryGet(string eventName, out EventDispatch dispatch) => _dispatchers.TryGetValue(eventName, out dispatch!);
}
