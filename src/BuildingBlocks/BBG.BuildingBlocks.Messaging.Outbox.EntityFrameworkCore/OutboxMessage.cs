using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;

public sealed class OutboxMessage
{
    private OutboxMessage() { }

    public Guid Id { get; private set; }
    public string EventName { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public DateTimeOffset OccurredOn { get; private set; }
    public DateTimeOffset? ProcessedOn { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public static OutboxMessage From(IntegrationEvent integrationEvent) => new()
    {
        Id = integrationEvent.EventId,
        EventName = IntegrationEvent.NameOf(integrationEvent.GetType()),
        Payload = IntegrationEventSerializer.Serialize(integrationEvent),
        OccurredOn = integrationEvent.OccurredOn
    };

    public OutgoingMessage ToOutgoing() => new(Id, EventName, Payload);

    public void MarkProcessed(DateTimeOffset now) => ProcessedOn = now;

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
    }
}
