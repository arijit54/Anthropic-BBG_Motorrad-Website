using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Road routes from an OSRM server (the same API on every server, so <see cref="FallbackRoadRouter"/> can try several).
/// Any failure means "no road route from this server".
/// </summary>
internal sealed class OsrmRoadRouter(HttpClient http, IMemoryCache cache, ILogger<OsrmRoadRouter> logger)
{
    public const string HttpClientName = "osrm";
    internal const int MaxGeometryLength = RideRoute.MaxGeometryLength - 10_000;

    public async Task<RoadRoute?> RouteAsync(string baseUrl, IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || stops.Count < 2) return null;

        // OSRM takes longitude first.
        var path = string.Join(';', stops.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Longitude:0.#####},{s.Latitude:0.#####}")));
        var url = $"{baseUrl.TrimEnd('/')}/route/v1/driving/{path}?overview=full&geometries=polyline&steps=false";
        if (cache.TryGetValue(url, out RoadRoute? cached)) return cached;

        try
        {
            var response = await http.GetFromJsonAsync<OsrmResponse>(url, cancellationToken);
            var route = response?.Routes?.FirstOrDefault();
            if (response?.Code != "Ok" || route is null || route.Legs is null)
            {
                logger.LogInformation("No road route between {Count} stops from {Server} (OSRM said {Code}).", stops.Count, baseUrl, response?.Code);
                return null;
            }

            // The full road line, thinned only where the road runs straight (OSRM's "simplified" line is cut down for
            // the whole route at once, so a long ride looked like straight lines when zoomed into the hills).
            var result = new RoadRoute(
                route.Distance / 1000.0,
                (int)Math.Round(route.Duration / 60.0),
                route.Geometry is null ? null : Polyline.Fit(Polyline.Decode(route.Geometry, 5), MaxGeometryLength),
                route.Legs.Select(l => l.Distance / 1000.0).ToList());
            cache.Set(url, result, TimeSpan.FromHours(12));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The road router {Server} is unavailable: {Problem}", baseUrl, ex.Message);
            return null;
        }
    }

    private sealed record OsrmResponse(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("routes")] List<OsrmRoute>? Routes);

    private sealed record OsrmRoute(
        [property: JsonPropertyName("distance")] double Distance,
        [property: JsonPropertyName("duration")] double Duration,
        [property: JsonPropertyName("geometry")] string? Geometry,
        [property: JsonPropertyName("legs")] List<OsrmLeg>? Legs);

    private sealed record OsrmLeg([property: JsonPropertyName("distance")] double Distance);
}
