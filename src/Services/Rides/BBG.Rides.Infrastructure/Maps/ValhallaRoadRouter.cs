using System.Net.Http.Json;
using System.Text.Json.Serialization;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Road routes from a Valhalla server (FOSSGIS runs a free one). Its legs come as precision-6 polylines; they are
/// joined, thinned to a point every ~20 m and re-encoded at precision 5, the format the website draws.
/// </summary>
internal sealed class ValhallaRoadRouter(HttpClient http, IMemoryCache cache, ILogger<ValhallaRoadRouter> logger)
{
    public const string HttpClientName = "valhalla";
    private const double MinStepKm = 0.02;

    public async Task<RoadRoute?> RouteAsync(string baseUrl, IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || stops.Count < 2) return null;

        var request = new
        {
            locations = stops.Select(s => new { lat = s.Latitude, lon = s.Longitude, type = "break" }),
            costing = "auto",
            units = "kilometers",
            directions_type = "none",
        };
        var key = "valhalla:" + string.Join(';', stops.Select(s => FormattableString.Invariant($"{s.Latitude:0.#####},{s.Longitude:0.#####}")));
        if (cache.TryGetValue(key, out RoadRoute? cached)) return cached;

        try
        {
            using var response = await http.PostAsJsonAsync($"{baseUrl.TrimEnd('/')}/route", request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("No road route between {Count} stops from {Server} (HTTP {Status}).", stops.Count, baseUrl, (int)response.StatusCode);
                return null;
            }
            var trip = (await response.Content.ReadFromJsonAsync<ValhallaResponse>(cancellationToken))?.Trip;
            if (trip?.Legs is not { Count: > 0 } legs || trip.Summary is null) return null;

            var result = new RoadRoute(trip.Summary.Length, (int)Math.Round(trip.Summary.Time / 60.0),
                Join(legs.Select(l => l.Shape ?? string.Empty)), legs.Select(l => l.Summary?.Length ?? 0).ToList());
            cache.Set(key, result, TimeSpan.FromHours(12));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The road router {Server} is unavailable: {Problem}", baseUrl, ex.Message);
            return null;
        }
    }

    internal static string Join(IEnumerable<string> legShapes)
    {
        var kept = new List<(double Lat, double Lon)>();
        foreach (var point in legShapes.SelectMany(shape => Polyline.Decode(shape, 6)))
        {
            if (kept.Count == 0 || GeoMath.HaversineKm(kept[^1].Lat, kept[^1].Lon, point.Lat, point.Lon) >= MinStepKm) kept.Add(point);
        }
        return Polyline.Encode(kept);
    }

    private sealed record ValhallaResponse([property: JsonPropertyName("trip")] ValhallaTrip? Trip);
    private sealed record ValhallaTrip(
        [property: JsonPropertyName("legs")] List<ValhallaLeg>? Legs,
        [property: JsonPropertyName("summary")] ValhallaSummary? Summary);
    private sealed record ValhallaLeg(
        [property: JsonPropertyName("shape")] string? Shape,
        [property: JsonPropertyName("summary")] ValhallaSummary? Summary);
    private sealed record ValhallaSummary(
        [property: JsonPropertyName("length")] double Length,
        [property: JsonPropertyName("time")] double Time);
}
