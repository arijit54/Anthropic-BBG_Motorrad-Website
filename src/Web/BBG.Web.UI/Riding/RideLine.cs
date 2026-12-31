using System.Text;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.Riding;

/// <summary>A ride's track as kept on the phone and drawn on its picture.</summary>
public static class RideLine
{
    private const int MostPoints = 700;
    private const double KmPerDegree = 111.195;

    /// <summary>The track as an encoded polyline, with only the points that make its shape.</summary>
    public static string Encode(IReadOnlyList<(double Lat, double Lon)> line)
    {
        var kept = line;
        for (var metres = 5.0; kept.Count > MostPoints || metres == 5; metres *= 1.6) kept = Simplify(line, metres);
        var text = new StringBuilder();
        int lat = 0, lon = 0;
        foreach (var p in kept)
        {
            Append((int)Math.Round(p.Lat * 1e5) - lat);
            Append((int)Math.Round(p.Lon * 1e5) - lon);
            (lat, lon) = ((int)Math.Round(p.Lat * 1e5), (int)Math.Round(p.Lon * 1e5));
        }
        return text.ToString();

        void Append(int value)
        {
            var rest = value < 0 ? ~(value << 1) : value << 1;
            for (; rest >= 0x20; rest >>= 5) text.Append((char)((0x20 | (rest & 0x1f)) + 63));
            text.Append((char)(rest + 63));
        }
    }

    /// <summary>
    /// The track for others to see: without everything within <paramref name="hideKm"/> of where it began and ended, so it
    /// doesn't lead to anyone's home. In pieces, where the ride passed there on the way.
    /// </summary>
    public static List<List<double[]>> WithoutEnds(string? geometry, double hideKm = 1)
    {
        var line = RiderDistances.Decode(geometry);
        var pieces = new List<List<double[]>>();
        if (line.Count < 2) return pieces;
        // Points can lie far apart on a straight road: fill in, so the cut is where it should be.
        var piece = new List<double[]>();
        double[]? shown = null;
        for (var i = 0; i < line.Count; i++)
        {
            var from = line[Math.Max(0, i - 1)];
            var steps = Math.Max(1, (int)Math.Ceiling(RiderDistances.StraightKm(from.Lat, from.Lon, line[i].Lat, line[i].Lon) / 0.2));
            for (var s = 1; s <= steps; s++)
            {
                var (lat, lon) = (from.Lat + (line[i].Lat - from.Lat) * s / steps, from.Lon + (line[i].Lon - from.Lon) * s / steps);
                if (Near(line[0]) || Near(line[^1])) { Close(); continue; }
                shown = [lat, lon];
                if (s == steps || piece.Count == 0) piece.Add(shown);

                bool Near((double Lat, double Lon) end) => RiderDistances.StraightKm(end.Lat, end.Lon, lat, lon) < hideKm;
            }
        }
        Close();
        return pieces;

        void Close()
        {
            if (shown is not null && piece.Count > 0 && piece[^1] != shown) piece.Add(shown); // up to the cut
            if (piece.Count > 1) pieces.Add(piece);
            (piece, shown) = ([], null);
        }
    }

    /// <summary>Douglas-Peucker without recursion: a long ride has tens of thousands of points.</summary>
    private static List<(double Lat, double Lon)> Simplify(IReadOnlyList<(double Lat, double Lon)> line, double metres)
    {
        if (line.Count < 3) return [.. line];
        var cos = Math.Cos(line[0].Lat * Math.PI / 180);
        var keep = new bool[line.Count];
        keep[0] = keep[^1] = true;
        var todo = new Stack<(int From, int To)>([(0, line.Count - 1)]);
        while (todo.TryPop(out var part))
        {
            var (farthest, at) = (metres / 1000, -1);
            for (var i = part.From + 1; i < part.To; i++)
                if (Off(line[i], line[part.From], line[part.To]) is var off && off > farthest) (farthest, at) = (off, i);
            if (at < 0) continue;
            keep[at] = true;
            todo.Push((part.From, at));
            todo.Push((at, part.To));
        }
        return [.. line.Where((_, i) => keep[i])];

        double Off((double Lat, double Lon) p, (double Lat, double Lon) a, (double Lat, double Lon) b)
        {
            var (px, py) = ((p.Lon - a.Lon) * KmPerDegree * cos, (p.Lat - a.Lat) * KmPerDegree);
            var (bx, by) = ((b.Lon - a.Lon) * KmPerDegree * cos, (b.Lat - a.Lat) * KmPerDegree);
            var length = bx * bx + by * by;
            var t = length == 0 ? 0 : Math.Clamp((px * bx + py * by) / length, 0, 1);
            return Math.Sqrt(Math.Pow(px - t * bx, 2) + Math.Pow(py - t * by, 2));
        }
    }
}
