using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <summary>Links that open a place or one leg of a route in Google Maps or Mappls, in the app where the phone has it.</summary>
public static class MapApps
{
    public static string GoogleTo(double latitude, double longitude) => $"https://www.google.com/maps/dir/?api=1&destination={At(latitude, longitude)}";

    public static string GoogleLeg(RouteStop from, RouteStop to) =>
        $"{GoogleTo(to.Latitude, to.Longitude)}&origin={At(from.Latitude, from.Longitude)}";

    /// <summary>Mappls documents from;to. Where it expects stops in between isn't clear.</summary>
    public static string MapplsLeg(double fromLatitude, double fromLongitude, double toLatitude, double toLongitude) =>
        $"https://mappls.com/direction?places={At(fromLatitude, fromLongitude)};{At(toLatitude, toLongitude)}";

    private static string At(double latitude, double longitude) => FormattableString.Invariant($"{latitude:0.#####},{longitude:0.#####}");
}
