using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using BBG.Rides.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Heights along a road from the free Terrain Tiles data set on AWS (Mapzen; NASA's SRTM in South Asia, about 30 m
/// between readings). A road cut into a steep slope reads a little too rough, so the line is smoothed and small
/// bumps don't count as climbing.
/// </summary>
internal sealed class TerrainRoadHeights(HttpClient http, IMemoryCache cache, IOptions<MapsOptions> options, ILogger<TerrainRoadHeights> logger) : IRoadHeights
{
    public const string HttpClientName = "terrain";
    private const int MaxZoom = 12, MinZoom = 5, MaxTiles = 150, MaxSamples = 6000, MaxPoints = 2000;
    private const double SmoothKm = 0.3, BumpMetres = 15;

    public async Task<RideClimbDto?> AlongAsync(string geometry, CancellationToken cancellationToken)
    {
        var url = options.Value.TerrainTileUrl;
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (cache.TryGetValue(("climb", geometry), out RideClimbDto? known)) return known;

        var road = Sample(Polyline.Decode(geometry, 5));
        if (road.Count < 2) return null;
        try
        {
            var metres = Smooth(road, await HeightsAsync(url, road, cancellationToken));
            var (up, down) = Climb(metres);
            var every = Math.Max(1, (int)Math.Ceiling(road.Count / (double)MaxPoints));
            var points = Enumerable.Range(0, road.Count).Where(i => i % every == 0 || i == road.Count - 1)
                .Select(i => new[] { Math.Round(road[i].Km, 2), Math.Round(metres[i]) }).ToList();
            var climb = new RideClimbDto(points, (int)Math.Round(up / 10) * 10, (int)Math.Round(down / 10) * 10);
            cache.Set(("climb", geometry), climb, TimeSpan.FromDays(7));
            return climb;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or EndOfStreamException
                                   || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("No terrain heights from {Server}: {Problem}", url, ex.Message);
            return null;
        }
    }

    /// <summary>Evenly spaced points along the road, every 100 m or, on long rides, a 6000th of it.</summary>
    internal static List<(double Lat, double Lon, double Km)> Sample(IReadOnlyList<(double Lat, double Lon)> line)
    {
        var samples = new List<(double, double, double)>();
        if (line.Count < 2) return samples;
        var legs = Enumerable.Range(1, line.Count - 1).Select(i => GeoMath.HaversineKm(line[i - 1].Lat, line[i - 1].Lon, line[i].Lat, line[i].Lon)).ToArray();
        var total = legs.Sum();
        var step = Math.Max(0.1, total / MaxSamples);
        double along = 0, next = 0;
        for (var i = 0; i < legs.Length; i++)
        {
            for (; next < along + legs[i]; next += step)
            {
                var t = (next - along) / legs[i];
                samples.Add((line[i].Lat + (line[i + 1].Lat - line[i].Lat) * t, line[i].Lon + (line[i + 1].Lon - line[i].Lon) * t, next));
            }
            along += legs[i];
        }
        samples.Add((line[^1].Lat, line[^1].Lon, total));
        return samples;
    }

    /// <summary>Total climb and descent; a change under <see cref="BumpMetres"/> is a bump in the data, not a hill.</summary>
    internal static (double Up, double Down) Climb(IReadOnlyList<double> metres)
    {
        double up = 0, down = 0, turn = metres[0];
        foreach (var m in metres)
        {
            var change = m - turn;
            if (Math.Abs(change) < BumpMetres) continue;
            if (change > 0) up += change; else down -= change;
            turn = m;
        }
        return (up, down);
    }

    private static double[] Smooth(List<(double Lat, double Lon, double Km)> road, double[] metres)
    {
        var smooth = new double[metres.Length];
        int from = 0, to = 0;
        double sum = 0;
        for (var i = 0; i < metres.Length; i++)
        {
            while (to < metres.Length && road[to].Km <= road[i].Km + SmoothKm) sum += metres[to++];
            while (road[from].Km < road[i].Km - SmoothKm) sum -= metres[from++];
            smooth[i] = sum / (to - from);
        }
        return smooth;
    }

    private async Task<double[]> HeightsAsync(string url, List<(double Lat, double Lon, double Km)> road, CancellationToken cancellationToken)
    {
        // The finest zoom that needs few enough tiles.
        var zoom = MaxZoom;
        var spots = Spots(road, zoom);
        while (zoom > MinZoom && spots.Select(s => s.Tile).Distinct().Count() > MaxTiles) spots = Spots(road, --zoom);

        var metres = new double[road.Count];
        await Parallel.ForEachAsync(spots.Select((s, i) => (s.Tile, s.X, s.Y, Index: i)).GroupBy(s => s.Tile),
            new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken }, async (group, ct) =>
            {
                var address = url.Replace("{z}", zoom.ToString()).Replace("{x}", group.Key.X.ToString()).Replace("{y}", group.Key.Y.ToString());
                var tile = TerrainTile.Read(await http.GetByteArrayAsync(address, ct));
                foreach (var s in group) metres[s.Index] = Math.Max(0, tile.At(s.X, s.Y));
            });
        return metres;
    }

    private static List<((int X, int Y) Tile, double X, double Y)> Spots(List<(double Lat, double Lon, double Km)> road, int zoom)
    {
        var n = 1 << zoom;
        return road.ConvertAll(p =>
        {
            var x = (p.Lon + 180) / 360 * n;
            var y = (1 - Math.Asinh(Math.Tan(p.Lat * Math.PI / 180)) / Math.PI) / 2 * n;
            var tile = ((int)Math.Clamp(x, 0, n - 1), (int)Math.Clamp(y, 0, n - 1));
            return (tile, (x - tile.Item1) * TerrainTile.Size, (y - tile.Item2) * TerrainTile.Size);
        });
    }
}
