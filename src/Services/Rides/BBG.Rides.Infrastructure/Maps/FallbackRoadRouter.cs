using System.Collections.Concurrent;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.Extensions.Options;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Tries the free road routers in turn (the OSRM servers, then Valhalla) and takes the first road route. Free public
/// routers are often busy, so one turning a request away no longer means straight lines. A router that failed rests
/// for a few minutes, so each change in the planner doesn't wait for it again.
/// <para>
/// A route may have any number of stops, but the routers take only so many at a time: a long one is measured in
/// sections that share their joining stop. Each section is cached, so changing one stop asks only about its section.
/// </para>
/// </summary>
internal sealed class FallbackRoadRouter(OsrmRoadRouter osrm, ValhallaRoadRouter valhalla, IOptions<MapsOptions> options, TimeProvider clock)
    : IRoadRouter
{
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Resting = new();

    internal const int MaxStopsPerRequest = 15;

    public async Task<RoadRoute?> RouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
    {
        if (stops.Count <= MaxStopsPerRequest) return await SectionAsync(stops, cancellationToken);

        var sections = new List<RoadRoute>();
        for (var from = 0; from < stops.Count - 1; from += MaxStopsPerRequest - 1)
        {
            // One after another: these are free public servers.
            var section = await SectionAsync(stops.Skip(from).Take(MaxStopsPerRequest).ToList(), cancellationToken);
            if (section is null) return null;
            sections.Add(section);
        }
        return new RoadRoute(sections.Sum(s => s.DistanceKm), sections.Sum(s => s.DurationMinutes),
            JoinLines(sections), sections.SelectMany(s => s.LegsKm).ToList());
    }

    private static string? JoinLines(IReadOnlyList<RoadRoute> sections)
    {
        if (sections.Any(s => s.Geometry is null)) return null;
        var points = new List<(double Lat, double Lon)>();
        foreach (var point in sections.SelectMany(s => Polyline.Decode(s.Geometry!, 5)))
        {
            if (points.Count == 0 || points[^1] != point) points.Add(point); // sections share their joining stop
        }
        return Polyline.Fit(points, OsrmRoadRouter.MaxGeometryLength);
    }

    private async Task<RoadRoute?> SectionAsync(IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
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
