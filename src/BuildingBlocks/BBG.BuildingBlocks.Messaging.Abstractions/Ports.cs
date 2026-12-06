namespace BBG.BuildingBlocks.Messaging.Abstractions;

/// <summary>
/// Application-facing port. Use cases never publish directly to the broker; they enqueue events
/// in the transactional outbox so the event is stored in the same transaction as the state change.
/// </summary>
public interface IIntegrationEventOutbox
{
    void Enqueue(IntegrationEvent integrationEvent);
}

/// <summary>Handles one integration event type. Implementations must be idempotent (at-least-once delivery).</summary>
public interface IIntegrationEventHandler<in TEvent> where TEvent : IntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

/// <summary>A serialized message ready for the wire.</summary>
public sealed record OutgoingMessage(Guid MessageId, string EventName, string Payload);

/// <summary>Infrastructure-facing port implemented by a concrete broker (RabbitMQ).</summary>
public interface IMessagePublisher
{
    Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken);
}
