using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BBG.Tracking.Infrastructure;

/// <summary>Deletes the last position of riders who stopped reporting without saying so (phone off, no signal at the end of the ride).</summary>
internal sealed class ForgetSilentRiders(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ForgetSilentRiders> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); // starting up comes first
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<IRiderOutRepository>().DeleteSilentSinceAsync(clock.GetUtcNow() - RiderOut.ShownFor, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Forgetting silent riders failed; trying again later");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { }
    }
}
