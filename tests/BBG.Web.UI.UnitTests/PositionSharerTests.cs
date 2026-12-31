using System.Net;
using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public sealed class PositionSharerTests
{
    private static readonly Guid Ride = Guid.NewGuid();

    private static GeoFix Fix(double lat) => new(lat, 88.3, 40, 90, 5, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Sends_only_the_newest_fix()
    {
        var api = new FakeTrackingApi();
        var gps = new FakeLocationSource();
        await using var sharer = new PositionSharer(api, gps);

        await sharer.StartAsync(Ride);
        await gps.Emit(Fix(22.1));
        await gps.Emit(Fix(22.2));
        await WaitUntil(() => api.Sent.Count > 0);

        Assert.Equal(22.2, api.Sent.Single().Single().Latitude);
        Assert.Equal(SharingState.Sharing, sharer.State);
    }

    [Fact]
    public async Task Switching_off_tells_the_club_so_silence_is_not_taken_for_trouble()
    {
        var api = new FakeTrackingApi();
        var gps = new FakeLocationSource();
        await using var sharer = new PositionSharer(api, gps);
        await sharer.StartAsync(Ride);
        await sharer.StopAsync();
        Assert.Equal(0, api.Stops); // never shared anything

        await sharer.StartAsync(Ride);
        await gps.Emit(Fix(22.1));
        await WaitUntil(() => sharer.State == SharingState.Sharing);
        await sharer.StopAsync();
        Assert.Equal(1, api.Stops);
    }

    [Fact]
    public async Task Stops_when_tracking_has_ended()
    {
        var api = new FakeTrackingApi { Reply = new ApiResult<PositionsAccepted>(null, "Live tracking has not been started for this ride.", HttpStatusCode.Conflict) };
        var gps = new FakeLocationSource();
        await using var sharer = new PositionSharer(api, gps);

        await sharer.StartAsync(Ride);
        await gps.Emit(Fix(22.1));
        await WaitUntil(() => sharer.State == SharingState.Stopped);

        Assert.True(gps.Stopped);
        Assert.Contains("not been started", sharer.Problem);
    }

    [Fact]
    public async Task Keeps_the_fix_and_retries_when_the_network_fails()
    {
        var api = new FakeTrackingApi { Reply = new ApiResult<PositionsAccepted>(null, "Request failed (503).", HttpStatusCode.ServiceUnavailable) };
        var gps = new FakeLocationSource();
        await using var sharer = new PositionSharer(api, gps);

        await sharer.StartAsync(Ride);
        await gps.Emit(Fix(22.1));
        await WaitUntil(() => sharer.State == SharingState.Retrying);
        Assert.False(gps.Stopped);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 50 && !condition(); i++) await Task.Delay(100);
        Assert.True(condition());
    }

    private sealed class FakeLocationSource : ILocationSource
    {
        private Func<GeoFix, Task>? _onFix;
        public bool Stopped { get; private set; }

        public Task Emit(GeoFix fix) => _onFix!(fix);

        public Task<GeoFix?> GetCurrentAsync(TimeSpan timeout) => Task.FromResult<GeoFix?>(null);

        public Task<IAsyncDisposable> WatchAsync(Func<GeoFix, Task> onFix, Func<string, Task> onError)
        {
            _onFix = onFix;
            return Task.FromResult<IAsyncDisposable>(new Stop(this));
        }

        private sealed class Stop(FakeLocationSource owner) : IAsyncDisposable
        {
            public ValueTask DisposeAsync() { owner.Stopped = true; return ValueTask.CompletedTask; }
        }
    }

    private sealed class FakeTrackingApi : ITrackingApi
    {
        public List<IReadOnlyList<GeoFix>> Sent { get; } = [];
        public ApiResult<PositionsAccepted> Reply { get; init; } = new(new PositionsAccepted(1, true), null, HttpStatusCode.OK);

        public Task<ApiResult<PositionsAccepted>> ReportPositionsAsync(Guid rideId, IReadOnlyList<GeoFix> positions, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add(positions);
            return Task.FromResult(Reply);
        }

        public int Stops { get; private set; }
        public Task<ApiResult> StopSharingAsync(Guid rideId, CancellationToken ct = default) { Stops++; return Task.FromResult(new ApiResult(null, HttpStatusCode.NoContent)); }
        public Task<ApiResult<LiveRide>> GetLiveRideAsync(Guid rideId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<LiveSession>> StartSessionAsync(Guid rideId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<LiveSession>> EndSessionAsync(Guid rideId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<SosAlert>> RaiseSosAsync(Guid rideId, BBG.Web.UI.Offline.WaitingSos sos, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<SosAlert>> AcknowledgeSosAsync(Guid alertId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<SosAlert>> ResolveSosAsync(Guid alertId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
