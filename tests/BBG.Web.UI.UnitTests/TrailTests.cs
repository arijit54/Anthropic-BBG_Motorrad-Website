using System.Text;
using System.Text.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public sealed class TrailTests
{
    private static readonly Guid Me = Guid.NewGuid(), Ride = Guid.NewGuid();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(-3);
    private readonly Phone _phone = new();

    private static GeoFix At(double lat, double lon, int second = 0, double accuracy = 5) =>
        new(lat, lon, null, null, accuracy, Start.AddSeconds(second));

    // 11.1 km north, with stops at the start, half-way (a little off the road) and the end.
    private static readonly RouteStop[] Stops = [new("Start", 27.00, 88), new("Lake", 27.05, 88.0005), new("Camp", 27.10, 88)];
    private static TrailGuide Northward() => TrailGuide.ForRoute(Encode((27.00, 88), (27.05, 88), (27.10, 88)), Stops)!;

    [Fact]
    public void Tells_the_next_stop_and_what_is_left()
    {
        var guide = Northward();
        var place = guide.Locate(At(27.02, 88.0003));
        Assert.Equal((true, "Lake", 3.3, 8.9), (place.OnRoute, place.NextStop, Math.Round(place.ToNextStop!.Value.Km, 1), Math.Round(place.KmToEnd!.Value, 1)));
        Assert.True(place.ToNextStop.Value.ByRoad);

        Assert.Equal("Camp", guide.Locate(At(27.0495, 88)).NextStop); // arrived at the lake
        Assert.Null(guide.Locate(At(27.0998, 88)).NextStop);
    }

    [Fact]
    public void Away_from_the_road_it_points_back_to_it()
    {
        var guide = Northward();
        var before = guide.Locate(At(27.02, 88.05));
        Assert.Equal((false, false, "west", "Start"), (before.OnRoute, before.Joined, before.Direction, before.NextStop));

        guide.Locate(At(27.02, 88));
        var off = guide.Locate(At(27.03, 88.004)); // 400 m east
        Assert.Equal((false, true, "west", "Lake"), (off.OnRoute, off.Joined, off.Direction, off.NextStop));
        Assert.Equal(0.4, off.Km, 1);
        Assert.Equal(27.03, off.NearestPoint[0], 3);
        Assert.False(off.ToNextStop!.Value.ByRoad);
    }

    [Fact]
    public void An_out_and_back_road_is_followed_in_order()
    {
        var guide = TrailGuide.ForRoute(Encode((27.00, 88), (27.10, 88), (27.00, 88)), [new("Start", 27.00, 88), new("Pass", 27.10, 88), new("Home", 27.00, 88)])!;
        Assert.Equal("Pass", guide.Locate(At(27.05, 88)).NextStop); // the first time past here
        for (var lat = 27.06; lat < 27.099; lat += 0.01) guide.Locate(At(lat, 88));
        guide.Locate(At(27.10, 88));
        for (var lat = 27.09; lat > 27.051; lat -= 0.01) guide.Locate(At(lat, 88));
        var back = guide.Locate(At(27.05, 88));
        Assert.Equal(("Home", 5.6), (back.NextStop, Math.Round(back.KmToEnd!.Value, 1)));
    }

    [Fact]
    public async Task Records_movement_but_not_standing_vague_fixes_or_jumps()
    {
        var recorder = new TrackRecorder(_phone);
        await recorder.LoadAsync(Ride, Me);
        Assert.False(await recorder.AddAsync(At(27, 88))); // not started
        await recorder.StartAsync(Me);
        Assert.True(await recorder.AddAsync(At(27, 88, 0)));
        Assert.False(await recorder.AddAsync(At(27.00005, 88, 5)));            // 5 m
        Assert.False(await recorder.AddAsync(At(27.001, 88, 10, accuracy: 90)));
        Assert.False(await recorder.AddAsync(At(27.5, 88, 15)));               // 55 km in 15 s
        Assert.True(await recorder.AddAsync(At(27.001, 88, 20)));
        Assert.Equal(0.11, recorder.Km, 2);
    }

    [Fact]
    public async Task An_old_position_far_away_is_thrown_out_once_the_real_ones_agree()
    {
        var recorder = new TrackRecorder(_phone);
        await recorder.LoadAsync(Ride, Me);
        await recorder.StartAsync(Me);
        await recorder.AddAsync(At(26.7, 88.4, 0)); // where the phone was last week
        for (var i = 1; i <= 10; i++) await recorder.AddAsync(At(27 + i * 0.0005, 88, i * 5));
        Assert.Equal(6, recorder.Points.Count);
        Assert.InRange(recorder.Km, 0.2, 0.3);
        await recorder.AddAsync(At(27.5, 88, 55));  // a single wild one later is still ignored
        await recorder.AddAsync(At(27.006, 88, 60));
        Assert.Equal(7, recorder.Points.Count);
    }

    [Fact]
    public async Task A_closed_app_goes_on_with_the_same_track()
    {
        var recorder = new TrackRecorder(_phone);
        await recorder.LoadAsync(Ride, Me);
        await recorder.StartAsync(Me);
        for (var i = 0; i < 503; i++) await recorder.AddAsync(At(27 + i * 0.0005, 88, i * 5));

        var reopened = new TrackRecorder(_phone); // never told to stop
        await reopened.LoadAsync(Ride, Me);
        Assert.Equal((500, true), (reopened.Points.Count, reopened.WasRecording));
        await reopened.StartAsync(Me);
        for (var i = 503; i < 520; i++) await reopened.AddAsync(At(27 + i * 0.0005, 88, i * 5));
        await reopened.StopAsync();

        var last = new TrackRecorder(_phone);
        await last.LoadAsync(Ride, Me);
        Assert.Equal((517, false), (last.Points.Count, last.WasRecording));
        Assert.Equal(27 + 519 * 0.0005, last.Points[^1].Latitude, 5);
        Assert.Equal(reopened.Km, last.Km, 3);

        await last.LoadAsync(Ride, Guid.NewGuid()); // someone else on this phone
        Assert.Empty(last.Points);
        await last.ClearAllAsync();
        Assert.Empty(_phone.Items);
    }

    [Fact]
    public async Task Only_the_latest_tracks_are_kept()
    {
        for (var i = 0; i <= TrackRecorder.Keep; i++)
        {
            var recorder = new TrackRecorder(_phone);
            await recorder.LoadAsync(Guid.NewGuid(), Me);
            await recorder.StartAsync(Me);
            for (var n = 0; n < 10; n++) await recorder.AddAsync(At(27 + n * 0.001, 88, n * 10));
            await recorder.StopAsync();
        }
        Assert.Equal(TrackRecorder.Keep * 2 + 1, _phone.Items.Count);
    }

    [Fact]
    public async Task Warns_after_leaving_the_route_and_says_when_back()
    {
        var (gps, sound) = (new Gps(), new Sound());
        await using var trail = new TrailMode(gps, new TrackRecorder(_phone), sound);
        await trail.LoadAsync(Ride, Me);
        trail.SetRoute(Encode((27.00, 88), (27.10, 88)), Stops);
        await trail.StartAsync();

        for (var i = 0; i < 5; i++) await gps.Emit(At(27.02, 88.05, i));     // not there yet: no warning
        await gps.Emit(At(27.02, 88, 10));
        await gps.Emit(At(27.021, 88.01, 11));                               // one stray fix
        await gps.Emit(At(27.022, 88, 12));
        Assert.Empty(sound.Heard);

        for (var i = 0; i < 5; i++) await gps.Emit(At(27.03, 88.01, 20 + i));
        Assert.Equal([true], sound.Heard);
        Assert.True(trail.OffRoute);
        await gps.Emit(At(27.03, 88, 60));
        Assert.Equal([true, false], sound.Heard);
        Assert.False(trail.OffRoute);

        await trail.StopAsync();
        Assert.Equal((false, 0), (trail.IsOn, gps.Watching));
    }

    [Fact]
    public async Task Says_once_to_fill_up_before_a_long_stretch_without_fuel()
    {
        var (gps, sound) = (new Gps(), new Sound());
        await using var trail = new TrailMode(gps, new TrackRecorder(_phone), sound);
        await trail.LoadAsync(Ride, Me);
        trail.SetRoute(Encode((27, 88), (28.8, 88)), [new("Start", 27, 88), new("Finish", 28.8, 88)]); // 200 km north
        trail.SetPlaces([new("F", 27.27, 88, "Rongli pump", "", "", false, 0, [30])]);
        await trail.StartAsync();

        await gps.Emit(At(27.1, 88));
        Assert.EndsWith("fuel in 19 km", TrailWords.For(trail)!.Detail);
        Assert.Empty(sound.Heard);
        for (var i = 0; i < 4; i++) await gps.Emit(At(27.24 + i * 0.002, 88, i));
        Assert.Equal([false], sound.Heard);
        Assert.Contains("Fill up in", TrailWords.For(trail)!.Detail);
        Assert.Contains("(Rongli pump): no other pump on our map for 170 km", TrailWords.For(trail)!.Detail);
    }

    [Fact]
    public async Task The_way_back_follows_the_riders_own_track()
    {
        var gps = new Gps();
        await using var trail = new TrailMode(gps, new TrackRecorder(_phone), new Sound());
        await trail.LoadAsync(Ride, Me);
        await trail.StartAsync(); // no planned road at all
        for (var i = 0; i <= 40; i++) await gps.Emit(At(27 + i * 0.001, 88, i * 10));

        trail.GoBack();
        Assert.True(trail.GoingBack);
        await gps.Emit(At(27.03, 88, 500));
        Assert.Equal(("Where you started", 3.3), (trail.Place!.NextStop, Math.Round(trail.Place.ToNextStop!.Value.Km, 1)));
        await gps.Emit(At(27.0002, 88, 900));
        Assert.Equal((true, null), (trail.Place!.OnRoute, trail.Place.NextStop));
    }

    [Fact]
    public void Half_way_back_the_way_back_does_not_lead_out_again()
    {
        // 4 km out, 2 km back on the other side of the road, with fixes 80 m apart as on Android.
        var track = Enumerable.Range(0, 51).Select(i => new TrackPoint(27 + i * 0.00072, 88, Start.AddSeconds(i * 5)))
            .Concat(Enumerable.Range(1, 25).Select(i => new TrackPoint(27.036 - i * 0.00072, 88.00008, Start.AddSeconds(300 + i * 5)))).ToList();
        var place = TrailGuide.BackAlong(track)!.Locate(At(27.018, 88.00008));
        Assert.Equal(("Where you started", 2.0), (place.NextStop, Math.Round(place.KmToEnd!.Value, 1)));
    }

    [Fact]
    public async Task Leaving_the_page_stops_the_gps_but_keeps_the_recording_open()
    {
        var gps = new Gps();
        var trail = new TrailMode(gps, new TrackRecorder(_phone), new Sound());
        await trail.LoadAsync(Ride, Me);
        await trail.StartAsync();
        for (var i = 0; i < 3; i++) await gps.Emit(At(27 + i * 0.001, 88, i * 10));
        await trail.DisposeAsync();

        Assert.Equal(0, gps.Watching);
        var again = new TrackRecorder(_phone);
        await again.LoadAsync(Ride, Me);
        Assert.Equal((3, true), (again.Points.Count, again.WasRecording));
    }

    private static string Encode(params (double Lat, double Lon)[] points)
    {
        var text = new StringBuilder();
        long lat = 0, lon = 0;
        foreach (var p in points)
        {
            var (a, b) = ((long)Math.Round(p.Lat * 1e5), (long)Math.Round(p.Lon * 1e5));
            Write(a - lat); Write(b - lon);
            (lat, lon) = (a, b);
        }
        return text.ToString();

        void Write(long v)
        {
            v = v < 0 ? ~(v << 1) : v << 1;
            for (; v >= 0x20; v >>= 5) text.Append((char)((0x20 | (v & 0x1f)) + 63));
            text.Append((char)(v + 63));
        }
    }

    private sealed class Sound : ITrailSignal
    {
        public List<bool> Heard { get; } = [];
        public Task PrepareAsync() => Task.CompletedTask;
        public Task SoundAsync(bool offRoute) { Heard.Add(offRoute); return Task.CompletedTask; }
    }

    private sealed class Gps : ILocationSource
    {
        private Func<GeoFix, Task>? _onFix;
        public int Watching { get; private set; }
        public Task Emit(GeoFix fix) => _onFix!(fix);
        public Task<GeoFix?> GetCurrentAsync(TimeSpan timeout) => Task.FromResult<GeoFix?>(null);
        public Task<IAsyncDisposable> WatchAsync(Func<GeoFix, Task> onFix, Func<string, Task> onError)
        {
            (_onFix, Watching) = (onFix, Watching + 1);
            return Task.FromResult<IAsyncDisposable>(new Handle(this));
        }
        private sealed class Handle(Gps gps) : IAsyncDisposable
        {
            public ValueTask DisposeAsync() { gps.Watching--; return ValueTask.CompletedTask; }
        }
    }

    private sealed class Phone : IDeviceStore
    {
        public Dictionary<string, string> Items { get; } = [];
        public Task<T?> GetAsync<T>(string key) where T : class =>
            Task.FromResult(Items.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) : null);
        public Task SetAsync<T>(string key, T value) where T : class { Items[key] = JsonSerializer.Serialize(value, JsonSerializerOptions.Web); return Task.CompletedTask; }
        public Task RemoveAsync(string key) { Items.Remove(key); return Task.CompletedTask; }
    }
}
