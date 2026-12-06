using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>Road routes from an OSRM server. Any failure means "no road route", and the caller falls back.</summary>
internal sealed class OsrmRoadRouter(HttpClient http, IMemoryCache cache, IOptions<MapsOptions> options, ILogger<OsrmRoadRouter> logger)
    : IRoadRouter
{
    public const string HttpClientName = "osrm";

    public async Task<RoadRoute?> RouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
    {
        var baseUrl = options.Value.OsrmBaseUrl;
        if (string.IsNullOrWhiteSpace(baseUrl) || stops.Count < 2) return null;

        // OSRM takes longitude first.
        var path = string.Join(';', stops.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Longitude:0.#####},{s.Latitude:0.#####}")));
        var url = $"{baseUrl.TrimEnd('/')}/route/v1/driving/{path}?overview=simplified&geometries=polyline&steps=false";
        if (cache.TryGetValue(url, out RoadRoute? cached)) return cached;

        try
        {
            var response = await http.GetFromJsonAsync<OsrmResponse>(url, cancellationToken);
            var route = response?.Routes?.FirstOrDefault();
            if (response?.Code != "Ok" || route is null || route.Legs is null)
            {
                logger.LogInformation("No road route between {Count} stops (OSRM said {Code}).", stops.Count, response?.Code);
                return null;
            }

            var result = new RoadRoute(
                route.Distance / 1000.0,
                (int)Math.Round(route.Duration / 60.0),
                route.Geometry,
                route.Legs.Select(l => l.Distance / 1000.0).ToList());
            cache.Set(url, result, TimeSpan.FromHours(12));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The road router is unavailable; using straight-line distances.");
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
