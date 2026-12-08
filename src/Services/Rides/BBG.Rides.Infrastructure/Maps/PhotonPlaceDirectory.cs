using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using BBG.Rides.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Place search with Photon (komoot's free search over OpenStreetMap). Unlike Nominatim it matches as you type,
/// forgives typos and ranks places near the map's centre first, so "haldiram kol" or "dhaba kolaghat" find things.
/// Any failure means "nothing found here"; Nominatim's answers still come through.
/// </summary>
internal sealed class PhotonPlaceDirectory(
    HttpClient http, IMemoryCache cache, IOptions<MapsOptions> options, ILogger<PhotonPlaceDirectory> logger)
{
    public const string HttpClientName = "photon";

    public async Task<IReadOnlyList<PlaceDto>> SearchAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.PhotonBaseUrl)) return [];

        var url = $"{o.PhotonBaseUrl.TrimEnd('/')}/api/?limit=10&lang=en&q={Uri.EscapeDataString(text)}";
        if (nearLatitude is { } lat && nearLongitude is { } lon)
            url += string.Create(CultureInfo.InvariantCulture, $"&lat={lat:0.###}&lon={lon:0.###}");
        if (cache.TryGetValue(url, out IReadOnlyList<PlaceDto>? cached)) return cached!;

        try
        {
            var answer = await http.GetFromJsonAsync<PhotonAnswer>(url, cancellationToken);
            var countries = (o.CountryCodes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            IReadOnlyList<PlaceDto> found = (answer?.Features ?? [])
                .Where(f => countries.Length == 0 || countries.Contains(f.Properties?.CountryCode ?? "", StringComparer.OrdinalIgnoreCase))
                .Select(ToPlace).OfType<PlaceDto>().ToList();
            cache.Set(url, found, TimeSpan.FromHours(24));
            return found;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Photon place search is unavailable.");
            return [];
        }
    }

    internal static PlaceDto? ToPlace(PhotonFeature feature)
    {
        if (feature.Geometry?.Coordinates is not [var lon, var lat, ..] || feature.Properties is not { } p) return null;
        var street = string.Join(" ", new[] { p.HouseNumber, p.Street }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var name = !string.IsNullOrWhiteSpace(p.Name) ? p.Name! : street;
        if (string.IsNullOrWhiteSpace(name)) return null;

        var address = string.Join(", ", new[] { name, street, p.District, p.City, p.County, p.State, p.Country }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
        return new PlaceDto(Trim(name.Trim(), 120), Trim(address, 300), lat, lon);
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    internal sealed record PhotonAnswer([property: JsonPropertyName("features")] List<PhotonFeature>? Features);

    internal sealed record PhotonFeature(
        [property: JsonPropertyName("geometry")] PhotonGeometry? Geometry,
        [property: JsonPropertyName("properties")] PhotonProperties? Properties);

    internal sealed record PhotonGeometry([property: JsonPropertyName("coordinates")] double[]? Coordinates);

    internal sealed record PhotonProperties(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("housenumber")] string? HouseNumber,
        [property: JsonPropertyName("street")] string? Street,
        [property: JsonPropertyName("district")] string? District,
        [property: JsonPropertyName("city")] string? City,
        [property: JsonPropertyName("county")] string? County,
        [property: JsonPropertyName("state")] string? State,
        [property: JsonPropertyName("country")] string? Country,
        [property: JsonPropertyName("countrycode")] string? CountryCode);
}
