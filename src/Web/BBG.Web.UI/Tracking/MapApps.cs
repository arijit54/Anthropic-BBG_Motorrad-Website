using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <summary>Links that open a place or a route in Google Maps or Mappls, in the app where the phone has it.</summary>
public static class MapApps
{
    /// <summary>Google opens at most three stops between start and finish on a phone.</summary>
    private const int GoogleStops = 5;

    public static string GoogleTo(double latitude, double longitude) => $"https://www.google.com/maps/dir/?api=1&destination={At(latitude, longitude)}";

    public static string GoogleLeg(RouteStop from, RouteStop to) => Google([from, to]);

    /// <summary>Mappls documents from;to. Where it expects stops in between isn't clear, so a longer route goes leg by leg.</summary>
    public static string MapplsLeg(double fromLatitude, double fromLongitude, double toLatitude, double toLongitude) =>
        $"https://mappls.com/direction?places={At(fromLatitude, fromLongitude)};{At(toLatitude, toLongitude)}";

    /// <summary>The whole route through all its stops, in as many parts as Google needs; each part starts where the last one ended.</summary>
    public static IReadOnlyList<(RouteStop From, RouteStop To, string Url)> GoogleRoute(IReadOnlyList<RouteStop> stops)
    {
        var parts = new List<(RouteStop, RouteStop, string)>();
        for (var i = 0; i < stops.Count - 1; i += GoogleStops - 1)
        {
            var part = stops.Skip(i).Take(GoogleStops).ToList();
            parts.Add((part[0], part[^1], Google(part)));
        }
        return parts;
    }

    private static string Google(IReadOnlyList<RouteStop> stops)
    {
        var between = string.Join("%7C", stops.Skip(1).SkipLast(1).Select(s => At(s.Latitude, s.Longitude)));
        return $"https://www.google.com/maps/dir/?api=1&origin={At(stops[0].Latitude, stops[0].Longitude)}&destination={At(stops[^1].Latitude, stops[^1].Longitude)}"
            + (between.Length > 0 ? $"&waypoints={between}" : "");
    }

    private static string At(double latitude, double longitude) => FormattableString.Invariant($"{latitude:0.#####},{longitude:0.#####}");
}
