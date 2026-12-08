using System.Text;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>Google's encoded polyline format: precision 5 is what the website draws (and OSRM returns), Valhalla uses 6.</summary>
internal static class Polyline
{
    public static List<(double Lat, double Lon)> Decode(string encoded, int precision)
    {
        var factor = Math.Pow(10, precision);
        var points = new List<(double, double)>();
        int index = 0, lat = 0, lon = 0;
        while (index < encoded.Length)
        {
            lat += Next(encoded, ref index);
            if (index >= encoded.Length) break;
            lon += Next(encoded, ref index);
            points.Add((lat / factor, lon / factor));
        }
        return points;
    }

    public static string Encode(IEnumerable<(double Lat, double Lon)> points, int precision = 5)
    {
        var factor = Math.Pow(10, precision);
        var text = new StringBuilder();
        long lastLat = 0, lastLon = 0;
        foreach (var (pLat, pLon) in points)
        {
            long lat = (long)Math.Round(pLat * factor), lon = (long)Math.Round(pLon * factor);
            Write(text, lat - lastLat);
            Write(text, lon - lastLon);
            (lastLat, lastLon) = (lat, lon);
        }
        return text.ToString();
    }

    /// <summary>
    /// The road line, encoded at precision 5 and no longer than <paramref name="maxLength"/>: points are dropped where
    /// the road runs straight (Douglas-Peucker), first keeping every bend wider than 5 m, then coarser until it fits.
    /// Hairpins on mountain roads survive; long straight highways shrink to a handful of points.
    /// </summary>
    public static string Fit(IReadOnlyList<(double Lat, double Lon)> points, int maxLength)
    {
        var encoded = Encode(points);
        if (encoded.Length <= maxLength) return encoded;
        var importance = Importance(points);
        for (var tolerance = 5.0; tolerance < 100_000; tolerance *= 1.5)
        {
            encoded = Encode(points.Where((_, i) => importance[i] > tolerance));
            if (encoded.Length <= maxLength) break;
        }
        return encoded;
    }

    /// <summary>Douglas-Peucker with a tolerance in metres.</summary>
    public static List<(double Lat, double Lon)> Simplify(IReadOnlyList<(double Lat, double Lon)> points, double toleranceMetres)
    {
        var importance = Importance(points);
        return points.Where((_, i) => importance[i] > toleranceMetres).ToList();
    }

    /// <summary>
    /// One Douglas-Peucker pass to the end: each point's importance is the largest tolerance that still keeps it (its
    /// offset when chosen, never more than its parent's), so any tolerance is then a single cut. The ends always stay.
    /// Iterative, so a long route can't overflow the stack.
    /// </summary>
    private static double[] Importance(IReadOnlyList<(double Lat, double Lon)> points)
    {
        // In blocks, so the work stays proportional to the route's length even on evenly wiggling roads (where every
        // split peels off one point); the block ends are kept, a few hundred extra points on the longest ride.
        const int block = 2000;
        var importance = new double[points.Count];
        for (var start = 0; start < points.Count - 1; start += block)
            Importance(points, start, Math.Min(start + block, points.Count - 1), importance);
        if (points.Count > 0) importance[0] = importance[^1] = double.PositiveInfinity;
        return importance;
    }

    private static void Importance(IReadOnlyList<(double Lat, double Lon)> points, int first, int last, double[] importance)
    {
        importance[first] = importance[last] = double.PositiveInfinity;
        var spans = new Stack<(int From, int To, double Parent)>();
        spans.Push((first, last, double.PositiveInfinity));
        while (spans.Count > 0)
        {
            var (from, to, parent) = spans.Pop();
            double furthest = -1;
            var index = -1;
            for (var i = from + 1; i < to; i++)
            {
                var d = OffsetMetres(points[i], points[from], points[to]);
                if (d > furthest) (furthest, index) = (d, i);
            }
            if (index < 0) continue;
            var value = Math.Min(furthest, parent);
            importance[index] = value;
            spans.Push((from, index, value));
            spans.Push((index, to, value));
        }
    }

    // Distance from p to the segment a–b, on a local flat projection (fine at the scale of one road segment).
    private static double OffsetMetres((double Lat, double Lon) p, (double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        const double metresPerDegree = 111_320;
        var cos = Math.Cos(a.Lat * Math.PI / 180);
        double X((double Lat, double Lon) q) => (q.Lon - a.Lon) * metresPerDegree * cos;
        double Y((double Lat, double Lon) q) => (q.Lat - a.Lat) * metresPerDegree;
        double px = X(p), py = Y(p), bx = X(b), by = Y(b);
        var lengthSquared = bx * bx + by * by;
        var t = lengthSquared == 0 ? 0 : Math.Clamp((px * bx + py * by) / lengthSquared, 0, 1);
        double dx = px - t * bx, dy = py - t * by;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static int Next(string encoded, ref int index)
    {
        int result = 0, shift = 0, b;
        do
        {
            if (index >= encoded.Length) return 0;
            b = encoded[index++] - 63;
            result |= (b & 0x1f) << shift;
            shift += 5;
        } while (b >= 0x20);
        return (result & 1) != 0 ? ~(result >> 1) : result >> 1;
    }

    private static void Write(StringBuilder text, long value)
    {
        var v = value < 0 ? ~(value << 1) : value << 1;
        while (v >= 0x20)
        {
            text.Append((char)((0x20 | (v & 0x1f)) + 63));
            v >>= 5;
        }
        text.Append((char)(v + 63));
    }
}
