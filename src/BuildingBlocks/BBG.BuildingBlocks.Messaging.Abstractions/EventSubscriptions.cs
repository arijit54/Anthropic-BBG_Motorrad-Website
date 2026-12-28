using Microsoft.Extensions.DependencyInjection;

namespace BBG.BuildingBlocks.Messaging.Abstractions;

/// <summary>Runs the handler for one event: deserializes the payload and calls it inside the given DI scope.</summary>
public delegate Task EventDispatch(IServiceProvider scopedProvider, string payload, CancellationToken cancellationToken);

/// <summary>
/// The events this service subscribes to, by name, and how to dispatch each. Built once at startup and read by
/// whichever broker adapter consumes (RabbitMQ or Azure Service Bus).
/// </summary>
public sealed class EventSubscriptionRegistry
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

/// <summary>
/// Returned by a broker adapter's registration (AddMessaging). Subscribing the first event also starts the
/// adapter's consumer, so a service that only publishes never consumes.
/// </summary>
public sealed class MessagingBuilder
{
    private readonly IServiceCollection _services;
    private readonly Action<IServiceCollection> _addConsumer;
    private readonly EventSubscriptionRegistry _registry = new();
    private bool _consumerRegistered;

    public MessagingBuilder(IServiceCollection services, Action<IServiceCollection> addConsumer)
    {
        _services = services;
        _addConsumer = addConsumer;
    }

    /// <summary>Subscribes this service to <typeparamref name="TEvent"/> and routes it to <typeparamref name="THandler"/>.</summary>
    public MessagingBuilder Subscribe<TEvent, THandler>()
        where TEvent : IntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        _services.AddScoped<IIntegrationEventHandler<TEvent>, THandler>();
        _registry.Add(IntegrationEvent.NameOf<TEvent>(), static (sp, payload, ct) =>
            sp.GetRequiredService<IIntegrationEventHandler<TEvent>>()
              .HandleAsync(IntegrationEventSerializer.Deserialize<TEvent>(payload), ct));

        if (!_consumerRegistered)
        {
            _services.AddSingleton(_registry);
            _addConsumer(_services);
            _consumerRegistered = true;
        }

        return this;
    }
}
