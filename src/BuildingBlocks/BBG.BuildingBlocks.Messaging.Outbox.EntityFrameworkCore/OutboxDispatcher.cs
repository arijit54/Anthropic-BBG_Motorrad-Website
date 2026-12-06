using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(2);
    public int BatchSize { get; set; } = 50;
    public int MaxAttempts { get; set; } = 10;
}

/// <summary>
/// Relays committed outbox messages to the broker. Delivery is at-least-once: a crash between publish and
/// "mark processed" re-publishes, so every consumer is written to be idempotent.
/// </summary>
internal sealed class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopeFactory,
    IMessagePublisher publisher,
    TimeProvider clock,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDispatcher<TContext>> logger) : BackgroundService where TContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollingInterval);
        try
        {
            do
            {
                try
                {
                    await DispatchBatchAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Outbox dispatch cycle failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // graceful shutdown
        }
    }

    private async Task DispatchBatchAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var o = options.Value;

        var batch = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedOn == null && m.Attempts < o.MaxAttempts)
            .OrderBy(m => m.OccurredOn)
            .Take(o.BatchSize)
            .ToListAsync(ct);

        if (batch.Count == 0) return;

        foreach (var message in batch)
        {
            try
            {
                await publisher.PublishAsync(message.ToOutgoing(), ct);
                message.MarkProcessed(clock.GetUtcNow());
            }
            catch (Exception ex)
            {
                message.MarkFailed(ex.Message);
                logger.LogWarning(ex, "Publishing outbox message {Id} ({Event}) failed", message.Id, message.EventName);
                break; // preserve ordering: stop the batch at the first failure
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
