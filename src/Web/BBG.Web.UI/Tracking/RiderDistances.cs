using System.Globalization;
using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <param name="ByRoad">Measured along the ride's planned road; otherwise in a straight line.</param>
public readonly record struct RiderDistance(double Km, bool ByRoad)
{
    /// <summary>Phones are only accurate to some metres, so nothing finer than 50 m, then 10 m, is claimed.</summary>
    public string Text => Km switch
    {
        < 0.05 => "< 50 m",
        < 0.995 => $"{Math.Round(Km * 100) * 10:0} m",
        < 9.95 => string.Create(CultureInfo.InvariantCulture, $"{Km:0.0} km"),
        _ => $"{Km:0} km"
    };
}

/// <summary>The stretch of the planned road a silent rider may be on by now.</summary>
public sealed record RoadAhead(double Km, bool ToTheEnd, IReadOnlyList<double[]> Points);

public sealed record RiderLink(LiveRider From, LiveRider To, RiderDistance Distance);

/// <summary>
/// How far riders on the live map are from each other. When both are on the ride's planned road the distance
/// follows it (in the hills a straight line across a valley says little); otherwise it is a straight line.
/// </summary>
public sealed class RiderDistances
{
    /// <summary>A rider further than this from the planned road is not on it.</summary>
    private const double OnRoadKm = 0.2;
    /// <summary>A road can pass the same place twice (out and back): passes about as near as the nearest all count.</summary>
    private const double SamePlaceKm = 0.025;
    private const double KmPerDegree = 111.195;

    private readonly double[] _x = [], _y = [], _along = [];
    private readonly double _cos = 1;
    private readonly Dictionary<Guid, (double Lat, double Lon, IReadOnlyList<double> Along)> _progress = [];

    /// <param name="routeGeometry">The planned road as an encoded polyline (precision 5), or null when there is none.</param>
    public RiderDistances(string? routeGeometry = null)
    {
        var points = Decode(routeGeometry);
        if (points.Count < 2) return;

        // Flat map around the middle of the ride: accurate to well under 1% over a day's ride.
        _cos = Math.Cos(points.Average(p => p.Lat) * Math.PI / 180);
        (_x, _y, _along) = (new double[points.Count], new double[points.Count], new double[points.Count]);
        for (var i = 0; i < points.Count; i++)
        {
            (_x[i], _y[i]) = (points[i].Lon * KmPerDegree * _cos, points[i].Lat * KmPerDegree);
            if (i > 0) _along[i] = _along[i - 1] + StraightKm(points[i - 1].Lat, points[i - 1].Lon, points[i].Lat, points[i].Lon);
        }
    }

    public RiderDistance Between(LiveRider a, LiveRider b)
    {
        var straight = StraightKm(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
        var (along, other) = (Progress(a), Progress(b));
        if (along.Count == 0 || other.Count == 0) return new RiderDistance(straight, ByRoad: false);

        var road = along.Min(x => other.Min(y => Math.Abs(x - y)));
        return new RiderDistance(Math.Max(road, straight), ByRoad: true);
    }

    /// <summary>
    /// The gaps worth drawing: each rider joined to the group by the shortest gap (a minimum spanning tree), so
    /// a convoy reads as a chain instead of a web of every pair.
    /// </summary>
    public IReadOnlyList<RiderLink> Gaps(IReadOnlyList<LiveRider> riders)
    {
        if (riders.Count < 2) return [];
        var links = new List<RiderLink>(riders.Count - 1);
        var nearest = riders.Skip(1).ToDictionary(r => r.MemberId, r => new RiderLink(riders[0], r, Between(riders[0], r)));
        while (nearest.Count > 0)
        {
            var next = nearest.Values.MinBy(l => l.Distance.Km)!;
            nearest.Remove(next.To.MemberId);
            links.Add(next);
            foreach (var link in nearest.Values.ToList())
            {
                var distance = Between(next.To, link.To);
                if (distance.Km < link.Distance.Km) nearest[link.To.MemberId] = new RiderLink(next.To, link.To, distance);
            }
        }
        return links;
    }

    /// <summary>
    /// How far along the planned road a rider can be, <paramref name="km"/> after they were last seen. Null when that
    /// can't be told: no planned road, off it, or on a part the ride passes twice.
    /// </summary>
    public RoadAhead? Ahead(LiveRider rider, double km)
    {
        if (km < 0.5 || Progress(rider) is not [var from]) return null;
        var end = Math.Min(from + km, _along[^1]);
        if (end - from < 0.5) return null;

        var points = new List<double[]> { PointAt(from) };
        for (var i = 0; i < _along.Length; i++)
            if (_along[i] > from && _along[i] < end) points.Add([_y[i] / KmPerDegree, _x[i] / (KmPerDegree * _cos)]);
        points.Add(PointAt(end));
        return new RoadAhead(end - from, end >= _along[^1], points);
    }

    private double[] PointAt(double along)
    {
        var i = Math.Clamp(Array.BinarySearch(_along, along) is var at && at < 0 ? ~at : at, 1, _along.Length - 1);
        var length = _along[i] - _along[i - 1];
        var t = length == 0 ? 0 : (along - _along[i - 1]) / length;
        return [(_y[i - 1] + t * (_y[i] - _y[i - 1])) / KmPerDegree, (_x[i - 1] + t * (_x[i] - _x[i - 1])) / (KmPerDegree * _cos)];
    }

    /// <summary>Where along the planned road the rider is, in km from the start; empty when they are not on it.</summary>
    private IReadOnlyList<double> Progress(LiveRider rider)
    {
        if (_x.Length == 0) return [];
        if (_progress.TryGetValue(rider.MemberId, out var known) && known.Lat == rider.Latitude && known.Lon == rider.Longitude) return known.Along;

        var (px, py) = (rider.Longitude * KmPerDegree * _cos, rider.Latitude * KmPerDegree);
        // The nearest point of each separate pass of the road by the rider.
        var passes = new List<(double Off, double Along)>();
        (double Off, double Along)? pass = null;
        for (var i = 1; i < _x.Length; i++)
        {
            var (dx, dy) = (_x[i] - _x[i - 1], _y[i] - _y[i - 1]);
            var length = dx * dx + dy * dy;
            var t = length == 0 ? 0 : Math.Clamp(((px - _x[i - 1]) * dx + (py - _y[i - 1]) * dy) / length, 0, 1);
            var (ox, oy) = (px - _x[i - 1] - t * dx, py - _y[i - 1] - t * dy);
            var off = Math.Sqrt(ox * ox + oy * oy);
            var at = _along[i - 1] + t * (_along[i] - _along[i - 1]);

            if (off > OnRoadKm)
            {
                if (pass is { } done) passes.Add(done);
                pass = null;
            }
            else if (pass is not { } best)
            {
                pass = (off, at);
            }
            else if (at - best.Along > 2 * OnRoadKm + SamePlaceKm)
            {
                // Still near the rider after this much road: it turned round here, which is another pass.
                passes.Add(best);
                pass = (off, at);
            }
            else if (off < best.Off)
            {
                pass = (off, at);
            }
        }
        if (pass is { } last) passes.Add(last);

        IReadOnlyList<double> along = passes.Count == 0
            ? []
            : passes.Where(p => p.Off <= passes.Min(o => o.Off) + SamePlaceKm).Select(p => p.Along).ToList();
        _progress[rider.MemberId] = (rider.Latitude, rider.Longitude, along);
        return along;
    }

    public static double StraightKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double rad = Math.PI / 180;
        var h = Math.Pow(Math.Sin((lat2 - lat1) * rad / 2), 2)
            + Math.Cos(lat1 * rad) * Math.Cos(lat2 * rad) * Math.Pow(Math.Sin((lon2 - lon1) * rad / 2), 2);
        return 2 * 6371.0 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>Where a line begins and ends; null when it is none.</summary>
    public static ((double Lat, double Lon) From, (double Lat, double Lon) To)? Ends(string? encoded) =>
        Decode(encoded) is { Count: > 1 } line ? (line[0], line[^1]) : null;

    internal static List<(double Lat, double Lon)> Decode(string? encoded)
    {
        var points = new List<(double, double)>();
        if (string.IsNullOrEmpty(encoded)) return points;
        int index = 0, lat = 0, lon = 0;
        while (index < encoded.Length)
        {
            if (!Next(out var dLat) || !Next(out var dLon)) break; // cut short: use what there is
            points.Add(((lat += dLat) / 1e5, (lon += dLon) / 1e5));
        }
        return points;

        bool Next(out int delta)
        {
            int result = 0, shift = 0, chunk;
            delta = 0;
            do
            {
                if (index >= encoded.Length) return false;
                chunk = encoded[index++] - 63;
                result |= (chunk & 0x1f) << shift;
                shift += 5;
            } while (chunk >= 0x20);
            delta = (result & 1) != 0 ? ~(result >> 1) : result >> 1;
            return true;
        }
    }
}
