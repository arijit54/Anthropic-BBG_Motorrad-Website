using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Testing;

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public static FixedClock At(int year, int month, int day) => new(new DateTimeOffset(year, month, day, 8, 0, 0, TimeSpan.Zero));
    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class RecordingOutbox : IIntegrationEventOutbox
{
    public List<IntegrationEvent> Events { get; } = [];
    public void Enqueue(IntegrationEvent integrationEvent) => Events.Add(integrationEvent);
    public T Single<T>() where T : IntegrationEvent => Events.OfType<T>().Single();
}

public sealed class CountingUnitOfWork : IUnitOfWork
{
    public int Commits { get; private set; }
    public Task SaveChangesAsync(CancellationToken cancellationToken) { Commits++; return Task.CompletedTask; }
}
