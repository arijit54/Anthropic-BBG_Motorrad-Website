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
