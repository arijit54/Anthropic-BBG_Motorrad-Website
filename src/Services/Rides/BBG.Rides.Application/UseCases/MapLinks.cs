using System.Globalization;
using System.Text.RegularExpressions;

namespace BBG.Rides.Application.UseCases;

/// <summary>
/// What a captain may paste into the place search besides a name: coordinates ("22.5726, 88.3639") or a Google Maps
/// link, which pins any place Google knows even when the open map data doesn't have it. Short share links
/// (maps.app.goo.gl/…) are expanded by <see cref="Abstractions.IMapLinkResolver"/> first.
/// </summary>
public static partial class MapLinks
{
    public sealed record Pin(double? Latitude, double? Longitude, string? Name, string? Address)
    {
        public bool HasPosition => Latitude is not null && Longitude is not null;
    }

    /// <summary>"22.5726, 88.3639", "22.5726 88.3639" or "22.5726° N, 88.3639° E".</summary>
    public static bool TryCoordinates(string text, out double latitude, out double longitude)
    {
        latitude = longitude = 0;
        var m = CoordinatesPattern().Match(text);
        if (!m.Success) return false;
        latitude = Signed(m.Groups["lat"].Value, m.Groups["ns"].Value, "S");
        longitude = Signed(m.Groups["lon"].Value, m.Groups["ew"].Value, "W");
        return latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;
    }

    /// <summary>
    /// A link anywhere in the text: sharing from the Google Maps app often copies the place's name with it
    /// ("The Barfung Retreat https://maps.app.goo.gl/…").
    /// </summary>
    public static bool TryLink(string text, out Uri link)
    {
        link = null!;
        var m = LinkPattern().Match(text);
        return m.Success && Uri.TryCreate(m.Value.TrimEnd('.', ',', ')', ']', '"', '\''), UriKind.Absolute, out link!)
               && link.Scheme is "https" or "http";
    }

    /// <summary>Google's short share links, which redirect to the full map link.</summary>
    public static bool IsShortLink(Uri link) =>
        link.Host.Equals("maps.app.goo.gl", StringComparison.OrdinalIgnoreCase)
        || (link.Host.Equals("goo.gl", StringComparison.OrdinalIgnoreCase) && link.AbsolutePath.StartsWith("/maps", StringComparison.OrdinalIgnoreCase));

    /// <summary>google.com/maps…, google.co.in/maps…, maps.google.com/…</summary>
    public static bool IsGoogleMaps(Uri link) =>
        GoogleHost().IsMatch(link.Host)
        && (link.Host.StartsWith("maps.", StringComparison.OrdinalIgnoreCase) || link.AbsolutePath.StartsWith("/maps", StringComparison.OrdinalIgnoreCase));

    /// <summary>Hosts a short link may redirect through on its way to the map (Google's own).</summary>
    public static bool IsGoogleHost(Uri link) =>
        GoogleHost().IsMatch(link.Host) || link.Host.EndsWith("goo.gl", StringComparison.OrdinalIgnoreCase);

    /// <summary>The place a Google Maps link points at: its pin, else the map's centre, and its name when the link has one.</summary>
    public static Pin? Parse(Uri link)
    {
        if (!IsGoogleMaps(link)) return null;
        var whole = Uri.UnescapeDataString(link.OriginalString.Replace('+', ' '));

        // The place's own pin (!3d…!4d…) beats the map's centre (@lat,lon,zoom), which is only where the view was.
        double? lat = null, lon = null;
        if (PinPattern().Match(whole) is { Success: true } pin) (lat, lon) = (Number(pin.Groups[1].Value), Number(pin.Groups[2].Value));

        string? name = null, address = null;
        if (PlacePattern().Match(link.AbsolutePath) is { Success: true } place)
            (name, address) = Split(Uri.UnescapeDataString(place.Groups[1].Value.Replace('+', ' ')));

        foreach (var key in new[] { "q", "query", "destination", "daddr", "ll", "center" })
        {
            if (QueryValue(link, key) is not { } value) continue;
            if (TryCoordinates(value, out var qLat, out var qLon)) { lat ??= qLat; lon ??= qLon; }
            else if (name is null && !string.IsNullOrWhiteSpace(value)) (name, address) = Split(value);
        }

        if (lat is null && CentrePattern().Match(whole) is { Success: true } centre)
            (lat, lon) = (Number(centre.Groups[1].Value), Number(centre.Groups[2].Value));
        if (lat is not (>= -90 and <= 90) || lon is not (>= -180 and <= 180)) lat = lon = null;

        return lat is null && name is null ? null : new Pin(lat, lon, name, address);
    }

    private static (string Name, string? Address) Split(string text)
    {
        var parts = text.Trim().Split(',', 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.Length > 1 && parts[1].Length > 0 ? text.Trim() : null);
    }

    private static string? QueryValue(Uri link, string key)
    {
        foreach (var pair in link.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0].Equals(key, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(kv[1].Replace('+', ' ')).Trim();
        }
        return null;
    }

    private static double Number(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static double Signed(string number, string hemisphere, string negative)
    {
        var value = Number(number);
        return hemisphere.Equals(negative, StringComparison.OrdinalIgnoreCase) ? -Math.Abs(value) : value;
    }

    [GeneratedRegex(@"^\s*(?<lat>-?\d{1,2}\.\d+)\s*°?\s*(?<ns>[NS])?\s*[,;\s]\s*(?<lon>-?\d{1,3}\.\d+)\s*°?\s*(?<ew>[EW])?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex CoordinatesPattern();

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"!3d(-?\d{1,2}\.\d+)!4d(-?\d{1,3}\.\d+)")]
    private static partial Regex PinPattern();

    [GeneratedRegex(@"@(-?\d{1,2}\.\d+),(-?\d{1,3}\.\d+)")]
    private static partial Regex CentrePattern();

    [GeneratedRegex(@"/maps/place/([^/@]+)", RegexOptions.IgnoreCase)]
    private static partial Regex PlacePattern();

    [GeneratedRegex(@"^(www\.|maps\.)?google\.[a-z]{2,3}(\.[a-z]{2})?$", RegexOptions.IgnoreCase)]
    private static partial Regex GoogleHost();
}
