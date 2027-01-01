using System.Net;
using System.Text.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;
using BBG.Web.UI.Riding;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public class RideSharerTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly RouteStop Lake = new("Mirik Lake", 26.9, 88.18);

    private sealed class Store : IDeviceStore
    {
        public Dictionary<string, string> Kept { get; } = [];
        public Task<T?> GetAsync<T>(string key) where T : class => Task.FromResult(Kept.TryGetValue(key, out var v) ? JsonSerializer.Deserialize<T>(v) : null);
        public Task SetAsync<T>(string key, T value) where T : class { Kept[key] = JsonSerializer.Serialize(value); return Task.CompletedTask; }
        public Task RemoveAsync(string key) { Kept.Remove(key); return Task.CompletedTask; }
    }

    private sealed class Club : IRidersOutApi
    {
        public HttpStatusCode? Fails { get; set; }
        public (Guid Ride, GeoFix Fix, RouteStop? To)? Shown { get; private set; }
        public int Reports { get; private set; }
        private ApiResult Answer => Fails is { } f ? new("No", f) : new(null, HttpStatusCode.NoContent);
        public Task<ApiResult<List<RiderOut>>> ListAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult> ShareAsync(Guid rideId, GeoFix fix, RouteStop? destination, CancellationToken ct = default)
        {
            Reports++;
            if (Fails is null) Shown = (rideId, fix, destination);
            return Task.FromResult(Answer);
        }
        public Task<ApiResult> StopAsync(CancellationToken ct = default)
        {
            if (Fails is null) Shown = null;
            return Task.FromResult(Answer);
        }
    }

    private sealed class Tape : IRideTape
    {
        private TapeState? _state;
        public List<RideFix> Fixes { get; } = [];
        public bool WorksInBackground => true;
        public Task<TapeState?> GetAsync() => Task.FromResult(_state);
        public Task<string?> StartAsync(Guid rideId, Guid memberId) { _state = new(rideId, memberId, true, null); return Task.FromResult<string?>(null); }
        public Task<IReadOnlyList<RideFix>> ReadAsync(int skip) => Task.FromResult<IReadOnlyList<RideFix>>(Fixes.Skip(skip).Take(IRideTape.Batch).ToList());
        public Task StopAsync() { _state = _state! with { Running = false }; return Task.CompletedTask; }
        public Task ClearAsync() { _state = null; Fixes.Clear(); return Task.CompletedTask; }
    }

    private readonly Store _store = new();
    private readonly Club _club = new();
    private readonly Tape _tape = new();

    private (RideRecorder Recorder, RideSharer Sharer) Open()
    {
        var recorder = new RideRecorder(_tape, new RideBook(_store, null!));
        return (recorder, new RideSharer(recorder, _store, _club));
    }

    private async Task<(RideRecorder Recorder, RideSharer Sharer)> RideAsync(bool share)
    {
        var (recorder, sharer) = Open();
        await recorder.StartAsync(Me);
        await sharer.BeginAsync(new RidePlan(default, share, To: Lake));
        _tape.Fixes.Add(new RideFix(DateTimeOffset.UtcNow, 27, 88.3, 72, 90, 8, 400));
        return (recorder, sharer);
    }

    private static async Task Until(Func<bool> so)
    {
        for (var i = 0; i < 80 && !so(); i++) await Task.Delay(100);
        Assert.True(so());
    }

    [Fact]
    public async Task Others_see_a_rider_who_shares_without_speed_until_the_ride_ends()
    {
        var (recorder, sharer) = await RideAsync(share: true);
        await Until(() => sharer.LastSentAt is not null);
        Assert.Equal((recorder.RideId, 27.0, Lake), (_club.Shown!.Value.Ride, _club.Shown.Value.Fix.Latitude, _club.Shown.Value.To));
        Assert.Null(_club.Shown.Value.Fix.SpeedKmh);

        await recorder.ForgetAsync();
        await Until(() => _club.Shown is null);
        Assert.Null(sharer.Plan);
        Assert.Empty(_store.Kept);
    }

    [Fact]
    public async Task Nothing_is_sent_unless_the_rider_shares_and_switching_off_takes_it_back()
    {
        var (_, sharer) = await RideAsync(share: false);
        await Task.Delay(RideRecorder.ReadEvery * 1.5);
        Assert.Equal(0, _club.Reports);

        await sharer.ChangeAsync(p => p with { Share = true });
        await Until(() => _club.Shown is not null);
        await sharer.ChangeAsync(p => p with { Share = false });
        await Until(() => _club.Shown is null);
        Assert.Equal(Lake, sharer.Plan!.To);
    }

    [Fact]
    public async Task A_position_that_could_not_be_taken_back_is_taken_back_when_the_app_opens_again()
    {
        var (recorder, sharer) = await RideAsync(share: true);
        await Until(() => sharer.LastSentAt is not null);
        _club.Fails = HttpStatusCode.ServiceUnavailable;
        await recorder.ForgetAsync();
        await Task.Delay(50);
        sharer.Dispose();
        Assert.NotNull(_club.Shown);

        _club.Fails = null;
        await Open().Sharer.PickUpAsync();
        await Until(() => _club.Shown is null);
    }

    [Fact]
    public async Task A_ride_picked_up_after_a_restart_keeps_its_destination_and_goes_on_sharing()
    {
        var (first, closed) = await RideAsync(share: true);
        closed.Dispose();
        await first.DisposeAsync();

        var (recorder, sharer) = Open();
        await recorder.PickUpAsync(Me);
        await sharer.PickUpAsync();
        Assert.Equal(Lake, sharer.Plan!.To);
        await Until(() => _club.Shown is not null);
    }
}
