using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

internal enum DeliveryOutcome { Handled, NoHandler, Failed }

internal sealed record DeliveryResult(DeliveryOutcome Outcome, Exception? Error = null);

/// <summary>
/// Runs one message's handler. Each attempt gets a fresh DI scope (e.g. a new DbContext, which resolves
/// optimistic-concurrency conflicts); after the last failed attempt the caller dead-letters the message.
/// </summary>
internal static class EventDelivery
{
    public static async Task<DeliveryResult> DeliverAsync(
        EventSubscriptionRegistry registry,
        IServiceScopeFactory scopeFactory,
        string eventName,
        string payload,
        int maxAttempts,
        ILogger logger,
        CancellationToken cancellationToken,
        Func<int, TimeSpan>? retryDelay = null)
    {
        if (!registry.TryGet(eventName, out var dispatch)) return new DeliveryResult(DeliveryOutcome.NoHandler);

        maxAttempts = Math.Max(1, maxAttempts);
        retryDelay ??= attempt => TimeSpan.FromMilliseconds(200 * attempt);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await dispatch(scope.ServiceProvider, payload, cancellationToken);
                return new DeliveryResult(DeliveryOutcome.Handled);
            }
            catch (Exception ex) when (attempt < maxAttempts && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Attempt {Attempt}/{Max} failed for {Event}; retrying", attempt, maxAttempts, eventName);
                await Task.Delay(retryDelay(attempt), cancellationToken);
            }
            catch (Exception ex)
            {
                return new DeliveryResult(DeliveryOutcome.Failed, ex);
            }
        }
    }
}
