using System.Collections.Concurrent;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.Extensions.Options;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Tries the free road routers in turn (the OSRM servers, then Valhalla) and takes the first road route. Free public
/// routers are often busy, so one turning a request away no longer means straight lines. A router that failed rests
/// for a few minutes, so each change in the planner doesn't wait for it again.
/// </summary>
internal sealed class FallbackRoadRouter(OsrmRoadRouter osrm, ValhallaRoadRouter valhalla, IOptions<MapsOptions> options, TimeProvider clock)
    : IRoadRouter
{
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Resting = new();

    public async Task<RoadRoute?> RouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var routers = new List<(string Server, Func<Task<RoadRoute?>> Route)>();
        foreach (var server in new[] { o.OsrmBaseUrl }.Concat((o.OsrmFallbackBaseUrls ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            if (!string.IsNullOrWhiteSpace(server)) routers.Add((server, () => osrm.RouteAsync(server, stops, cancellationToken)));
        }
        if (!string.IsNullOrWhiteSpace(o.ValhallaBaseUrl)) routers.Add((o.ValhallaBaseUrl, () => valhalla.RouteAsync(o.ValhallaBaseUrl, stops, cancellationToken)));

        // Resting routers are tried last rather than skipped: better slow than straight lines.
        var now = clock.GetUtcNow();
        foreach (var (server, route) in routers.OrderBy(r => Resting.TryGetValue(r.Server, out var until) && until > now))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await route() is { } road)
            {
                Resting.TryRemove(server, out _);
                return road;
            }
            Resting[server] = clock.GetUtcNow() + o.RouterRestAfterFailure;
        }
        return null;
    }

    internal static void ForgetFailures() => Resting.Clear(); // tests
}
