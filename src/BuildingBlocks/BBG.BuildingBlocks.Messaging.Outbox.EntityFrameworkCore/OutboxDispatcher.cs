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
    /// <summary>How often to look while there is something to send, or something was just queued.</summary>
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(2);
    /// <summary>
    /// How often to look otherwise: only a safety net for what a crash left behind. Asking every second kept an idle
    /// service busy enough for Azure to bill it as active.
    /// </summary>
    public TimeSpan IdlePollingInterval { get; set; } = TimeSpan.FromMinutes(1);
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
    OutboxSignal signal,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDispatcher<TContext>> logger) : BackgroundService where TContext : DbContext
{
    /// <summary>A queued message is committed moments later; keep looking this long for it.</summary>
    private static readonly TimeSpan CommitWindow = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        var activeUntil = DateTimeOffset.MinValue;
        try
        {
            while (true)
            {
                try
                {
                    if (await DispatchBatchAsync(stoppingToken)) activeUntil = clock.GetUtcNow() + CommitWindow;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Outbox dispatch cycle failed");
                    activeUntil = clock.GetUtcNow() + CommitWindow;
                }

                if (clock.GetUtcNow() < activeUntil)
                {
                    await Task.Delay(o.PollingInterval, stoppingToken);
                }
                else if (await signal.WaitAsync(o.IdlePollingInterval, stoppingToken))
                {
                    activeUntil = clock.GetUtcNow() + CommitWindow;
                    await Task.Delay(TimeSpan.FromMilliseconds(100), stoppingToken); // the commit usually takes less
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // graceful shutdown
        }
    }

    /// <returns>True when there was something to send.</returns>
    private async Task<bool> DispatchBatchAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var o = options.Value;

        var batch = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedOn == null && m.Attempts < o.MaxAttempts)
            .OrderBy(m => m.OccurredOn)
            .Take(o.BatchSize)
            .ToListAsync(ct);

        if (batch.Count == 0) return false;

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
        return true;
    }
}
