using BBG.Notifications.Application.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Infrastructure;

/// <summary>
/// Looks for due bike reminders soon after the service starts and every hour while it runs. The services sleep when
/// nobody uses the club's site; the daily-reminders workflow wakes them each morning, so a reminder never waits for a visitor.
/// </summary>
internal sealed class BikeReminderWatch(IServiceScopeFactory scopes, ILogger<BikeReminderWatch> logger) : BackgroundService
{
    // Riders waiting for a page come first; Members is starting at the same time.
    private static readonly TimeSpan SettleFor = TimeSpan.FromSeconds(60), CheckEvery = TimeSpan.FromHours(1), RetryAfter = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(SettleFor, stoppingToken);
            while (true)
            {
                var wait = CheckEvery;
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var sent = await scope.ServiceProvider.GetRequiredService<BikeReminderNotifier>().SendDueAsync(stoppingToken);
                    if (sent > 0) logger.LogInformation("Sent {Count} bike reminder(s)", sent);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Looking for due bike reminders failed; trying again in {RetryAfter}", RetryAfter);
                    wait = RetryAfter;
                }
                await Task.Delay(wait, stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
    }
}
