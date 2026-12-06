using Microsoft.Extensions.Options;
using Yarp.ReverseProxy;

namespace BBG.Gateway;

public sealed class WakeUpOptions
{
    public const string SectionName = "WakeUp";

    /// <summary>Off by default. Turn on where the host stops idle services (e.g. Render's free plan).</summary>
    public bool Enabled { get; set; }

    /// <summary>At most one wake-up round per interval; keep it below the host's idle timeout.</summary>
    public double IntervalMinutes { get; set; } = 10;
}

/// <summary>
/// On hosts that stop idle services, a service wakes only when it gets an HTTP request. Services that mostly
/// consume broker messages (Rides, Notifications) would then sleep through a registration or an SOS waiting in
/// their queue. While people use the site, this pings every backend's /health/live so they all wake together
/// and stay awake. It carries no business data: services still talk REST and messages still go via the broker.
/// </summary>
public sealed class BackendWakeUp(
    IProxyStateLookup proxyState,
    IHttpClientFactory httpClientFactory,
    IOptions<WakeUpOptions> options,
    TimeProvider clock,
    ILogger<BackendWakeUp> logger)
{
    public const string HttpClientName = "wake-up";
    private long _nextDueTicks;

    public void OnActivity()
    {
        var o = options.Value;
        if (!o.Enabled) return;

        var now = clock.GetUtcNow().UtcTicks;
        var due = Interlocked.Read(ref _nextDueTicks);
        if (now < due) return;
        if (Interlocked.CompareExchange(ref _nextDueTicks, now + TimeSpan.FromMinutes(o.IntervalMinutes).Ticks, due) != due) return;

        _ = Task.Run(WakeAllAsync);
    }

    private async Task WakeAllAsync()
    {
        var http = httpClientFactory.CreateClient(HttpClientName);
        var addresses = proxyState.GetClusters()
            .SelectMany(c => c.Destinations.Values)
            .Select(d => d.Model.Config.Address)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await Task.WhenAll(addresses.Select(async address =>
        {
            try
            {
                using var response = await http.GetAsync(new Uri(new Uri(address), "health/live"));
                logger.LogDebug("Wake-up {Address}: {Status}", address, (int)response.StatusCode);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                logger.LogInformation("Wake-up {Address} did not answer: {Message}", address, ex.Message);
            }
        }));
    }
}
