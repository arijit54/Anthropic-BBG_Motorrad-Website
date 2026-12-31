using System.Text.Json.Serialization;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;

namespace BBG.Web.UI.Tracking;

public readonly record struct TrackPoint(double Latitude, double Longitude, DateTimeOffset At);

/// <summary>
/// Records where the rider went, on their phone only: it is never sent anywhere. Saved every few points, so a dead
/// battery or a closed app loses a minute at most, and recording goes on where it stopped.
/// </summary>
public sealed class TrackRecorder(IDeviceStore store)
{
    /// <summary>Tracks kept, like saved rides: a long day is some hundred kilobytes in a small store.</summary>
    public const int Keep = 3;
    private const string IndexKey = "bbg.tracks";
    private const double MinStepKm = 0.012, TooVagueMetres = 60, FastestKmh = 250;
    private const int ChunkSize = 200, SaveEvery = 5, FixesToBelieve = 5;

    private readonly List<TrackPoint> _points = [];
    private Info? _info;
    private Guid _rideId;
    private int _unsaved;
    private (TrackPoint Last, int Agreeing)? _elsewhere;

    /// <summary>What the store holds beside the points, which lie in chunks so that saving stays quick.</summary>
    internal sealed record Info(Guid MemberId, DateTimeOffset StartedAt, int Points, bool Recording);
    internal sealed record Chunk([property: JsonPropertyName("p")] double[][] Points);

    public IReadOnlyList<TrackPoint> Points => _points;
    public double Km { get; private set; }
    /// <summary>Counts how often a wrong first position was thrown away.</summary>
    public int Restarts { get; private set; }
    public DateTimeOffset? StartedAt => _info?.StartedAt;

    /// <summary>Trail mode was on when the page closed: the rider expects it to go on.</summary>
    public bool WasRecording => _info?.Recording == true;

    private static string KeyOf(Guid ride) => $"bbg.track.{ride}";
    private static string KeyOf(Guid ride, int chunk) => $"bbg.track.{ride}.{chunk}";

    public async Task LoadAsync(Guid rideId, Guid memberId)
    {
        (_rideId, _info, Km, _unsaved) = (rideId, null, 0, 0);
        _points.Clear();
        if (await store.GetAsync<Info>(KeyOf(rideId)) is not { } info || info.MemberId != memberId) return;
        _info = info;
        for (var chunk = 0; chunk * ChunkSize < info.Points; chunk++)
            foreach (var p in (await store.GetAsync<Chunk>(KeyOf(rideId, chunk)))?.Points ?? [])
                if (p.Length == 3) Append(new TrackPoint(p[0], p[1], DateTimeOffset.FromUnixTimeSeconds((long)p[2])));
    }

    public async Task StartAsync(Guid memberId)
    {
        _info = new Info(memberId, _info?.StartedAt ?? DateTimeOffset.UtcNow, _points.Count, Recording: true);
        var index = await store.GetAsync<List<Guid>>(IndexKey) ?? [];
        index.Remove(_rideId);
        index.Insert(0, _rideId);
        foreach (var old in index.Skip(Keep)) await RemoveKeysAsync(old);
        await store.SetAsync(IndexKey, index.Take(Keep).ToList());
        await store.SetAsync(KeyOf(_rideId), _info);
    }

    /// <returns>Whether the fix became a point: standing still, vague fixes and GPS jumps don't.</returns>
    public async Task<bool> AddAsync(GeoFix fix)
    {
        if (_info is not { Recording: true } || fix.AccuracyMetres > TooVagueMetres) return false;
        var point = new TrackPoint(Math.Round(fix.Latitude, 5), Math.Round(fix.Longitude, 5), fix.RecordedAt);
        if (_points.Count > 0)
        {
            var last = _points[^1];
            var (km, hours) = (RiderDistances.StraightKm(last.Latitude, last.Longitude, point.Latitude, point.Longitude), (point.At - last.At).TotalHours);
            // Two fixes with vague positions differ without anyone moving.
            if (hours <= 0 || km < Math.Max(MinStepKm, (fix.AccuracyMetres ?? 0) / 2000)) return false;
            if (km / hours > FastestKmh && !await BelieveJumpAsync(point)) return false;
        }
        _elsewhere = null;
        Append(point);
        if (++_unsaved >= SaveEvery) await SaveAsync();
        return true;
    }

    /// <summary>
    /// A jump is a bad fix, unless the ones after it agree: then the earlier position was the wrong one. Phones often
    /// begin with an old position far away, which must not be part of the track.
    /// </summary>
    private async Task<bool> BelieveJumpAsync(TrackPoint point)
    {
        var agrees = _elsewhere is { } e && (point.At - e.Last.At).TotalHours is > 0 and var hours
            && RiderDistances.StraightKm(e.Last.Latitude, e.Last.Longitude, point.Latitude, point.Longitude) / hours <= FastestKmh;
        _elsewhere = (point, agrees ? _elsewhere!.Value.Agreeing + 1 : 1);
        if (_elsewhere.Value.Agreeing < FixesToBelieve) return false;
        if (_points.Count == 1)
        {
            _points.Clear();
            _unsaved = 0;
            Restarts++;
            await SaveAsync();
        }
        return true;
    }

    public async Task StopAsync()
    {
        if (_info is null) return;
        _info = _info with { Recording = false };
        await SaveAsync();
    }

    public async Task DeleteAsync()
    {
        await RemoveKeysAsync(_rideId);
        var index = await store.GetAsync<List<Guid>>(IndexKey) ?? [];
        if (index.Remove(_rideId)) await store.SetAsync(IndexKey, index);
        (_info, Km, _unsaved) = (null, 0, 0);
        _points.Clear();
    }

    /// <summary>Signing out: tracks are personal.</summary>
    public async Task ClearAllAsync()
    {
        foreach (var ride in await store.GetAsync<List<Guid>>(IndexKey) ?? []) await RemoveKeysAsync(ride);
        await store.RemoveAsync(IndexKey);
    }

    private void Append(TrackPoint point)
    {
        if (_points.Count > 0) Km += RiderDistances.StraightKm(_points[^1].Latitude, _points[^1].Longitude, point.Latitude, point.Longitude);
        _points.Add(point);
    }

    /// <summary>Writes the chunks that changed since the last time, then how many points count.</summary>
    public async Task SaveAsync()
    {
        if (_info is null) return;
        for (var chunk = (_points.Count - _unsaved) / ChunkSize; chunk * ChunkSize < _points.Count && _unsaved > 0; chunk++)
            await store.SetAsync(KeyOf(_rideId, chunk), new Chunk([.. _points.Skip(chunk * ChunkSize).Take(ChunkSize)
                .Select(p => new[] { p.Latitude, p.Longitude, p.At.ToUnixTimeSeconds() })]));
        _unsaved = 0;
        _info = _info with { Points = _points.Count };
        await store.SetAsync(KeyOf(_rideId), _info);
    }

    private async Task RemoveKeysAsync(Guid ride)
    {
        var points = (await store.GetAsync<Info>(KeyOf(ride)))?.Points ?? 0;
        for (var chunk = 0; chunk * ChunkSize < points + SaveEvery; chunk++) await store.RemoveAsync(KeyOf(ride, chunk));
        await store.RemoveAsync(KeyOf(ride));
    }
}
