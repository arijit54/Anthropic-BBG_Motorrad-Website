using System.Globalization;
using BBG.Web.UI.Riding;

namespace BBG.Mobile.Platforms.Android.Riding;

/// <summary>
/// The ride being recorded, in a file of the app's own: a first line saying whose ride it is, then a line per GPS reading,
/// written at once. The recording service writes, the pages read, both in the same process.
/// </summary>
internal static class RideTapeFile
{
    private static readonly Lock Gate = new();
    private static string FileName => Path.Combine(FileSystem.AppDataDirectory, "ride-tape.txt");

    private static List<RideFix>? _fixes;
    private static (Guid Ride, Guid Member)? _ride;
    private static StreamWriter? _writer;

    public static (Guid Ride, Guid Member)? Ride { get { lock (Gate) { Load(); return _ride; } } }

    public static void Begin(Guid ride, Guid member)
    {
        lock (Gate)
        {
            Load();
            if (_ride?.Ride == ride) return;
            Clear();
            (_ride, _fixes) = ((ride, member), []);
            Writer().WriteLine($"{ride};{member}");
            _writer!.Flush();
        }
    }

    public static void Add(RideFix fix)
    {
        lock (Gate)
        {
            Load();
            if (_ride is null || (_fixes!.Count > 0 && fix.At <= _fixes[^1].At)) return;
            _fixes.Add(fix);
            Writer().WriteLine(string.Join(';', new[] { fix.At.ToUnixTimeMilliseconds(), fix.Latitude, fix.Longitude, fix.SpeedKmh, fix.Heading, fix.Accuracy, fix.Altitude }
                .Select(v => v?.ToString("0.######", CultureInfo.InvariantCulture))));
            _writer!.Flush();
        }
    }

    public static IReadOnlyList<RideFix> Read(int skip, int most) { lock (Gate) { Load(); return _fixes!.Skip(skip).Take(most).ToList(); } }

    public static void Clear()
    {
        lock (Gate)
        {
            _writer?.Dispose();
            (_writer, _ride, _fixes) = (null, null, []);
            File.Delete(FileName);
        }
    }

    private static StreamWriter Writer() => _writer ??= new StreamWriter(FileName, append: true);

    private static void Load()
    {
        if (_fixes is not null) return;
        _fixes = [];
        if (!File.Exists(FileName)) return;
        foreach (var line in File.ReadLines(FileName))
        {
            var parts = line.Split(';');
            if (_ride is null)
            {
                if (parts.Length != 2 || !Guid.TryParse(parts[0], out var ride) || !Guid.TryParse(parts[1], out var member)) return; // damaged: as if there were none
                _ride = (ride, member);
                continue;
            }
            // The phone may have died in the middle of a line.
            if (parts.Length != 7) continue;
            var v = parts.Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : (double?)null).ToArray();
            if (v is [{ } at, { } lat, { } lon, ..]) _fixes.Add(new RideFix(DateTimeOffset.FromUnixTimeMilliseconds((long)at), lat, lon, v[3], v[4], v[5], v[6]));
        }
    }
}
