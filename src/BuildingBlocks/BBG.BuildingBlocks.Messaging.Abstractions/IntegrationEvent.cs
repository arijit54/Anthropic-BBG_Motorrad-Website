namespace BBG.BuildingBlocks.Messaging.Abstractions;

/// <summary>
/// Base type for every event that crosses a service boundary through the message broker.
/// The event name (used as routing key) is the CLR type name, so contract type names must be unique.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTimeOffset OccurredOn { get; init; } = DateTimeOffset.UtcNow;

    public static string NameOf(Type eventType) => eventType.Name;
    public static string NameOf<TEvent>() where TEvent : IntegrationEvent => NameOf(typeof(TEvent));
}
