using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;

/// <summary>Adds events to the same DbContext as the aggregate, so both are committed in one transaction.</summary>
internal sealed class EfCoreOutbox<TContext>(TContext context, OutboxSignal signal) : IIntegrationEventOutbox where TContext : DbContext
{
    public void Enqueue(IntegrationEvent integrationEvent)
    {
        context.Set<OutboxMessage>().Add(OutboxMessage.From(integrationEvent));
        signal.Pulse();
    }
}
