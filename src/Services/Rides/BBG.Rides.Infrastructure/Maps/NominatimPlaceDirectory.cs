using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using BBG.Rides.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Place names from a Nominatim server. The public server allows one request a second, so requests are spaced
/// out and answers cached. Any failure means "nothing found"; the planner still works by tapping the map.
/// </summary>
internal sealed class NominatimPlaceDirectory(
    HttpClient http, IMemoryCache cache, IOptions<MapsOptions> options, ILogger<NominatimPlaceDirectory> logger) : IPlaceDirectory
{
    public const string HttpClientName = "nominatim";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<PlaceDto>> SearchAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.NominatimBaseUrl)) return [];

        var url = $"{o.NominatimBaseUrl.TrimEnd('/')}/search?format=jsonv2&limit=6&q={Uri.EscapeDataString(text)}";
        if (!string.IsNullOrWhiteSpace(o.CountryCodes)) url += "&countrycodes=" + Uri.EscapeDataString(o.CountryCodes);
        if (nearLatitude is { } lat && nearLongitude is { } lon)
            // Prefer (not limit to) places within about 150 km of where the captain is looking.
            url += string.Create(CultureInfo.InvariantCulture, $"&viewbox={lon - 1.5:0.###},{lat + 1.5:0.###},{lon + 1.5:0.###},{lat - 1.5:0.###}");

        var found = await GetAsync<List<NominatimPlace>>(url, cancellationToken);
        return found?.Select(ToPlace).OfType<PlaceDto>().ToList() ?? [];
    }

    public async Task<PlaceDto?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.NominatimBaseUrl)) return null;

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{o.NominatimBaseUrl.TrimEnd('/')}/reverse?format=jsonv2&zoom=16&lat={latitude:0.#####}&lon={longitude:0.#####}");
        var place = await GetAsync<NominatimPlace>(url, cancellationToken);
        // Keep the exact point the captain tapped; the directory's point is only the nearest named thing.
        return place is null ? null : ToPlace(place) is { } named ? named with { Latitude = latitude, Longitude = longitude } : null;
    }

    private static PlaceDto? ToPlace(NominatimPlace p)
    {
        if (!double.TryParse(p.Lat, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
            !double.TryParse(p.Lon, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) return null;

        var address = p.DisplayName ?? string.Empty;
        var name = !string.IsNullOrWhiteSpace(p.Name) ? p.Name! : address.Split(',', 2)[0];
        if (string.IsNullOrWhiteSpace(name)) return null;
        // Names feed stop names, which are capped at 120 characters.
        return new PlaceDto(Trim(name.Trim(), 120), Trim(address, 300), lat, lon);
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private async Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken) where T : class
    {
        if (cache.TryGetValue(url, out T? cached)) return cached;

        await Gate.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(url, out cached)) return cached;
            var wait = _lastRequest.AddSeconds(1) - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellationToken);
            _lastRequest = DateTimeOffset.UtcNow;

            using var response = await http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Place lookup failed with HTTP {Status}.", (int)response.StatusCode);
                return null;
            }
            var result = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            if (result is not null) cache.Set(url, result, TimeSpan.FromHours(24));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The place directory is unavailable.");
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    private sealed record NominatimPlace(
        [property: JsonPropertyName("lat")] string? Lat,
        [property: JsonPropertyName("lon")] string? Lon,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("display_name")] string? DisplayName);
}
