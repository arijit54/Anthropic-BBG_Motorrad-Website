using System.Net;
using System.Text.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;
using BBG.Web.UI.Riding;

namespace BBG.Web.UI.UnitTests;

public class RideBookTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2027, 1, 10, 1, 0, 0, TimeSpan.Zero);

    private sealed class Store : IDeviceStore
    {
        public Dictionary<string, string> Kept { get; } = [];
        public Task<T?> GetAsync<T>(string key) where T : class => Task.FromResult(Kept.TryGetValue(key, out var v) ? JsonSerializer.Deserialize<T>(v) : null);
        public Task SetAsync<T>(string key, T value) where T : class { Kept[key] = JsonSerializer.Serialize(value); return Task.CompletedTask; }
        public Task RemoveAsync(string key) { Kept.Remove(key); return Task.CompletedTask; }
    }

    private sealed class Server : IRidingApi
    {
        public Dictionary<Guid, DayRide> Rides { get; } = [];
        public HttpStatusCode? Fails { get; set; }

        private Task<ApiResult<MyRiding>> Answer(Action? change = null)
        {
            if (Fails is { } status) return Task.FromResult(new ApiResult<MyRiding>(null, "No", status));
            change?.Invoke();
            var totals = new RidingTotals(Rides.Count, Rides.Values.Sum(r => (decimal)r.Km), 1, 0, 0, 0, null);
            return Task.FromResult(new ApiResult<MyRiding>(new(false, totals, totals, [.. Rides.Values.Select(r =>
                new RideLogEntry(r.Id, r.Name, r.StartedAt, r.EndedAt, (decimal)r.Km, r.MovingMinutes, r.Stops, r.ClimbMetres, r.HighestMetres, r.NewPlaces))]), null, HttpStatusCode.OK));
        }

        public Task<ApiResult<MyRiding>> GetAsync(CancellationToken ct = default) => Answer();
        public Task<ApiResult<MyRiding>> SaveAsync(DayRide ride, CancellationToken ct = default) => Answer(() => Rides[ride.Id] = ride);
        public Task<ApiResult<MyRiding>> RemoveAsync(Guid id, CancellationToken ct = default) => Answer(() => Rides.Remove(id));
        public Task<ApiResult> ShowOnLeaderboardAsync(bool show, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<List<LeaderboardRow>>> LeaderboardAsync(string by, string period, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class Tape : IRideTape
    {
        public List<RideFix> Fixes { get; } = [];
        public TapeState? State { get; set; }
        public bool WorksInBackground => true;
        public Task<TapeState?> GetAsync() => Task.FromResult(State);
        public Task<string?> StartAsync(Guid rideId, Guid memberId) { State = new(rideId, memberId, true, null); return Task.FromResult<string?>(null); }
        public Task<IReadOnlyList<RideFix>> ReadAsync(int skip) => Task.FromResult<IReadOnlyList<RideFix>>(Fixes.Skip(skip).Take(IRideTape.Batch).ToList());
        public Task StopAsync() { State = State! with { Running = false }; return Task.CompletedTask; }
        public Task ClearAsync() { State = null; Fixes.Clear(); return Task.CompletedTask; }
        public void Ride(int seconds, DateTimeOffset from)
        {
            for (var s = 0; s < seconds; s++) Fixes.Add(new(from.AddSeconds(s), 22.5 + s * 0.00015, 88.3, 60, 0, 5, 10));
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private readonly Store _store = new();
    private readonly Server _server = new();
    private readonly Tape _tape = new();
    private RideBook Book => new(_store, _server);

    private async Task<DayRide> RideAsync()
    {
        var recorder = new RideRecorder(_tape, Book);
        await recorder.StartAsync(Me);
        _tape.Ride(3000, T0);
        return (await recorder.FinishAsync())!;
    }

    [Fact]
    public async Task A_ride_without_signal_waits_and_is_sent_later_once()
    {
        _server.Fails = HttpStatusCode.ServiceUnavailable;
        var ride = await RideAsync();
        await Book.SyncAsync();
        Assert.False(Assert.Single(await Book.ListAsync()).Sent);

        _server.Fails = null;
        await Book.SyncAsync();
        Assert.True(Assert.Single(await Book.ListAsync()).Sent);
        Assert.Equal(ride.Km, Assert.Single(_server.Rides).Value.Km);
        Assert.InRange(ride.Km, 49, 51);
        Assert.Equal(5, ride.NewPlaces); // 22.5 to 22.95
        Assert.Null(_tape.State);
    }

    [Fact]
    public async Task A_ride_the_server_refuses_says_why_and_is_not_sent_again()
    {
        await RideAsync();
        _server.Fails = HttpStatusCode.BadRequest;
        await Book.SyncAsync();
        Assert.Equal("No", Assert.Single(await Book.ListAsync()).NotCounted);
        _server.Fails = null;
        await Book.SyncAsync();
        Assert.Empty(_server.Rides);
    }

    [Fact]
    public async Task Removing_without_signal_removes_it_everywhere_later()
    {
        var ride = await RideAsync();
        await Book.SyncAsync();
        _server.Fails = HttpStatusCode.ServiceUnavailable;
        await Book.RemoveAsync(ride.Id);
        await Book.SyncAsync();
        Assert.Empty(RideBook.Together(await Book.ListAsync(), await Book.SeenAsync()));

        _server.Fails = null;
        await Book.SyncAsync();
        Assert.Empty(_server.Rides);
    }

    [Fact]
    public async Task Places_are_new_once_and_another_rider_finds_an_empty_book()
    {
        Assert.Equal(5, (await RideAsync()).NewPlaces);
        Assert.Equal(0, (await RideAsync()).NewPlaces);
        await Book.OpenAsync(Me);
        Assert.Equal(2, (await Book.ListAsync()).Count);
        await Book.OpenAsync(Guid.NewGuid());
        Assert.Empty(await Book.ListAsync());
        Assert.DoesNotContain(_store.Kept.Keys, k => k.Contains("line"));
    }

    [Fact]
    public async Task A_closed_app_goes_on_with_the_ride_but_asks_after_a_long_while()
    {
        _tape.State = new(Guid.NewGuid(), Me, false, null);
        _tape.Ride(600, T0);
        var soon = new RideRecorder(_tape, Book, new Clock(T0.AddMinutes(15)));
        await soon.PickUpAsync(Me);
        Assert.True(soon.IsOn);
        Assert.InRange(soon.Meter.Km, 9.8, 10.2);

        _tape.State = _tape.State with { Running = false };
        var later = new RideRecorder(_tape, Book, new Clock(T0.AddHours(5)));
        await later.PickUpAsync(Me);
        Assert.Equal((false, true), (later.IsOn, later.IsUnfinished));
        Assert.NotNull(await later.FinishAsync());

        _tape.State = new(Guid.NewGuid(), Guid.NewGuid(), true, null); // someone else's
        await new RideRecorder(_tape, Book).PickUpAsync(Me);
        Assert.Null(_tape.State);
    }

    [Fact]
    public async Task Badges_go_by_riding_and_are_new_only_once()
    {
        var totals = new RidingTotals(12, 1_240, 10, 2_000, 26, 310, 3_990);
        var badges = Badges.For(new MyRiding(false, totals, totals, []), 9);
        Assert.Equal(["first-ride", "club-1", "day-100", "day-300", "km-1000", "high-2000", "places-25"], badges.Where(b => b.Earned).Select(b => b.Key));
        Assert.Equal("3,990 of 4,000 m", badges.Single(b => b.Key == "high-4000").Progress);
        Assert.Equal(7, (await Book.NewBadgesAsync(badges)).Count);
        Assert.Empty(await Book.NewBadgesAsync(badges));
        Assert.Equal("1,00,000", RideText.Number(100_000));
    }
}
