using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <summary>Where the rider is on the line they follow.</summary>
/// <param name="Km">Distance to the line, and <paramref name="Direction"/> to its nearest point ("north-east").</param>
/// <param name="Joined">They have been on the line; before that, being away from it is no reason to warn.</param>
/// <param name="NextStop">The next stop ahead, or null once the last one is passed.</param>
/// <param name="KmFromStart">How far along the line they are; null while away from it.</param>
/// <param name="KmToEnd">What is left of the line; null while away from it.</param>
public sealed record TrailPlace(
    bool OnRoute, bool Joined, double Km, string Direction, double[] NearestPoint,
    string? NextStop, RiderDistance? ToNextStop, double? KmToEnd, double? KmFromStart = null);

/// <summary>
/// Follows a rider along a line, on the phone alone: the ride's planned road with its stops, or their own recorded
/// track on the way back. It remembers how far they are, so a road the ride passes twice is followed in order.
/// </summary>
public sealed class TrailGuide
{
    /// <summary>Further than this from the line is off it. Roads on the map and GPS under trees are both some way out.</summary>
    public const double OffRouteKm = 0.15;
    private const double ArrivedKm = 0.1;
    private const double KmPerDegree = 111.195;

    private readonly double[] _x, _y, _along;
    private readonly double _cos;
    private readonly List<(string Name, double Lat, double Lon, double Along)> _stops = [];
    private double? _progress;

    private TrailGuide(IReadOnlyList<(double Lat, double Lon)> line, IEnumerable<(string Name, double Lat, double Lon)> stops)
    {
        _cos = Math.Cos(line.Average(p => p.Lat) * Math.PI / 180);
        _x = [.. line.Select(p => p.Lon * KmPerDegree * _cos)];
        _y = [.. line.Select(p => p.Lat * KmPerDegree)];
        _along = new double[line.Count];
        for (var i = 1; i < line.Count; i++)
            _along[i] = _along[i - 1] + RiderDistances.StraightKm(line[i - 1].Lat, line[i - 1].Lon, line[i].Lat, line[i].Lon);

        // The stops lie on the line in order. Stops can be a little off the road (a viewpoint, a hotel).
        var from = 0.0;
        foreach (var (name, lat, lon) in stops)
        {
            from = Nearest(lat, lon, from, double.MaxValue, earliestWithinKm: 0.05)!.Value.Along;
            _stops.Add((name, lat, lon, from));
        }
    }

    /// <summary>Null without a road line: straight lines between stops are nothing to keep a rider to.</summary>
    public static TrailGuide? ForRoute(string? geometry, IReadOnlyList<RouteStop>? stops)
    {
        var line = RiderDistances.Decode(geometry);
        return line.Count < 2 ? null : new TrailGuide(line, (stops ?? []).Select(s => (s.Name, s.Latitude, s.Longitude)));
    }

    public double LengthKm => _along[^1];

    /// <summary>The way back along a recorded track.</summary>
    public static TrailGuide? BackAlong(IReadOnlyList<TrackPoint> track) =>
        track.Count < 2 ? null : new TrailGuide(
            WithoutDetours(track),
            [("Where you started", track[0].Latitude, track[0].Longitude)]);

    /// <summary>
    /// The track backwards, without what was ridden twice: wherever it passes a place the rider had been at earlier, it
    /// goes on from the earliest time. Otherwise someone already half-way back would be sent out again.
    /// </summary>
    private static List<(double Lat, double Lon)> WithoutDetours(IReadOnlyList<TrackPoint> track)
    {
        const double stepKm = 0.01, samePlaceKm = 0.02, cell = 0.0002; // closer than two legs of a hairpin road usually are
        var points = new List<(double Lat, double Lon)> { (track[0].Latitude, track[0].Longitude) };
        for (var i = 1; i < track.Count; i++)
        {
            var ((aLat, aLon, _), (bLat, bLon, _)) = (track[i - 1], track[i]);
            var steps = Math.Clamp((int)Math.Ceiling(RiderDistances.StraightKm(aLat, aLon, bLat, bLon) / stepKm), 1, 1000);
            for (var s = 1; s <= steps; s++) points.Add((aLat + (bLat - aLat) * s / steps, aLon + (bLon - aLon) * s / steps));
        }

        static (int, int) CellOf((double Lat, double Lon) p) => ((int)Math.Floor(p.Lat / cell), (int)Math.Floor(p.Lon / cell));
        var first = new Dictionary<(int, int), int>();
        for (var i = 0; i < points.Count; i++) first.TryAdd(CellOf(points[i]), i);

        var back = new List<(double Lat, double Lon)> { points[^1] };
        for (var at = points.Count - 1; at > 0;)
        {
            var (y, x) = CellOf(points[at]);
            var next = at - 1;
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                    if (first.TryGetValue((y + dy, x + dx), out var earlier) && earlier < next
                        && RiderDistances.StraightKm(points[at].Lat, points[at].Lon, points[earlier].Lat, points[earlier].Lon) <= samePlaceKm)
                        next = earlier;
            back.Add(points[at = next]);
        }
        return back;
    }

    public TrailPlace Locate(GeoFix fix)
    {
        // Close to where they were is far more likely than another pass of the same road; only if not there, look everywhere.
        var limit = OffRouteKm + Math.Min(fix.AccuracyMetres ?? 0, 100) / 1000;
        var here = _progress is { } p && Nearest(fix.Latitude, fix.Longitude, p - 0.5, p + 2) is { } near && near.Off <= limit
            ? near
            : Nearest(fix.Latitude, fix.Longitude, 0, double.MaxValue, earliestWithinKm: 0.03)!.Value;

        var on = here.Off <= limit;
        if (on) _progress = here.Along;

        var next = _stops.FirstOrDefault(s => _progress is null || s.Along > _progress + (on ? ArrivedKm : 0));
        RiderDistance? toNext = next.Name is null ? null
            : on ? new RiderDistance(next.Along - here.Along, ByRoad: true)
            : new RiderDistance(RiderDistances.StraightKm(fix.Latitude, fix.Longitude, next.Lat, next.Lon), ByRoad: false);

        return new TrailPlace(on, _progress is not null, here.Off, Direction(fix.Latitude, fix.Longitude, here.Lat, here.Lon),
            [here.Lat, here.Lon], next.Name, toNext, on ? _along[^1] - here.Along : null, on ? here.Along : null);
    }

    private (double Off, double Along, double Lat, double Lon)? Nearest(double lat, double lon, double from, double to, double earliestWithinKm = 0)
    {
        var (px, py) = (lon * KmPerDegree * _cos, lat * KmPerDegree);
        (double Off, double Along, double X, double Y)? best = null;
        for (var i = 1; i < _x.Length; i++)
        {
            if (_along[i] < from || _along[i - 1] > to) continue;
            var (dx, dy, km) = (_x[i] - _x[i - 1], _y[i] - _y[i - 1], _along[i] - _along[i - 1]);
            var length = dx * dx + dy * dy;
            var t = length == 0 ? 0 : ((px - _x[i - 1]) * dx + (py - _y[i - 1]) * dy) / length;
            t = km == 0 ? 0 : Math.Clamp(t, Math.Clamp((from - _along[i - 1]) / km, 0, 1), Math.Clamp((to - _along[i - 1]) / km, 0, 1));
            var (x, y) = (_x[i - 1] + t * dx, _y[i - 1] + t * dy);
            var off = Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
            // Of two passes about as near, the first one: that is where a rider who just joined is.
            var margin = best is { } b && _along[i - 1] + t * km > b.Along + 0.5 ? earliestWithinKm : 0;
            if (best is null || off < best.Value.Off - margin) best = (off, _along[i - 1] + t * km, x, y);
        }
        return best is { } found ? (found.Off, found.Along, found.Y / KmPerDegree, found.X / (KmPerDegree * _cos)) : null;
    }

    private static readonly string[] Winds = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    internal static string Direction(double lat, double lon, double toLat, double toLon)
    {
        var bearing = Math.Atan2((toLon - lon) * Math.Cos(lat * Math.PI / 180), toLat - lat) * 180 / Math.PI;
        return Winds[(int)Math.Round((bearing + 360) / 45) % 8];
    }
}
