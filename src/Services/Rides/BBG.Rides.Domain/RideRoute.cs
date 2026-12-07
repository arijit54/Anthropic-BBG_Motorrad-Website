using BBG.BuildingBlocks.Common.Results;

namespace BBG.Rides.Domain;

/// <summary>How a ride's distance was worked out.</summary>
public enum RouteSource
{
    /// <summary>Typed in by hand (rides planned before routes existed).</summary>
    Manual = 0,

    /// <summary>Measured along the roads between the stops.</summary>
    Road = 1,

    /// <summary>The road planner was unavailable, so this is the straight-line distance between the stops.</summary>
    StraightLine = 2
}

/// <summary>What riders do at a stop, shown as its icon on the map.</summary>
public enum StopKind
{
    /// <summary>A point the route passes through.</summary>
    Waypoint = 0,
    Fuel = 1,

    /// <summary>Breakfast, lunch or dinner.</summary>
    Food = 2,

    /// <summary>A short break: chai, stretch, water.</summary>
    Break = 3,
    Viewpoint = 4,

    /// <summary>Everyone waits here until the sweep rider arrives.</summary>
    Regroup = 5,

    /// <summary>Where the ride stays the night.</summary>
    Overnight = 6
}

/// <summary>One point on a ride's route: the start, a stop along the way, or the finish.</summary>
public sealed class RouteStop
{
    public const int MaxNameLength = 120;

    private RouteStop() { } // EF Core

    private RouteStop(string name, double latitude, double longitude, StopKind kind)
    {
        Name = name;
        Latitude = latitude;
        Longitude = longitude;
        Kind = kind;
    }

    public string Name { get; private set; } = string.Empty;
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public StopKind Kind { get; private set; }

    public static Result<RouteStop> Create(string? name, double latitude, double longitude, StopKind kind = StopKind.Waypoint)
    {
        if (!Enum.IsDefined(kind)) return RideErrors.InvalidStopKind;
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength) return RideErrors.InvalidStopName;
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) ||
            latitude is < -90 or > 90 || longitude is < -180 or > 180) return RideErrors.InvalidStopPosition;

        // ~1 m precision is plenty and keeps the stored route small.
        return new RouteStop(trimmed, Math.Round(latitude, 5), Math.Round(longitude, 5), kind);
    }
}

/// <summary>
/// A planned route through every stop in order, as measured by a route planner.
/// <see cref="Geometry"/> is the road line as a Google encoded polyline (precision 5), or null for straight lines.
/// </summary>
public sealed record RideRoute(
    IReadOnlyList<RouteStop> Stops,
    double DistanceKm,
    int? DurationMinutes,
    string? Geometry,
    RouteSource Source)
{
    public const int MinStops = 2;
    public const int MaxStops = 15;
    public const int MaxGeometryLength = 200_000;
}

public static class GeoMath
{
    private const double EarthRadiusKm = 6371.0088;

    /// <summary>Great-circle distance between two points, in kilometres.</summary>
    public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double deg) => deg * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Straight-line distance through every stop in order.</summary>
    public static double PathKm(IReadOnlyList<RouteStop> stops)
    {
        double total = 0;
        for (var i = 1; i < stops.Count; i++)
            total += HaversineKm(stops[i - 1].Latitude, stops[i - 1].Longitude, stops[i].Latitude, stops[i].Longitude);
        return total;
    }
}
