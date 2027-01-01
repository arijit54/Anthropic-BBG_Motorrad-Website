using BBG.Testing;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Application.UseCases;
using BBG.Tracking.Domain;

namespace BBG.Tracking.UnitTests;

public class RidersOutTests
{
    private static readonly Caller Asha = new(Guid.NewGuid(), "Asha", false);
    private readonly Guid _ride = Guid.NewGuid();
    private readonly FixedClock _clock = FixedClock.At(2027, 1, 22);
    private readonly Riders _riders = new();
    private readonly CountingUnitOfWork _uow = new();

    private Task<BBG.BuildingBlocks.Common.Results.Result> Share(double lat, TimeSpan ago, DestinationReport? to = null, Guid? ride = null) =>
        new ShareMyRideHandler(_riders, _uow, _clock).HandleAsync(
            new ShareMyRideCommand(ride ?? _ride, Asha, new PositionReport(lat, 88.3, 72, 90, 8, _clock.Now - ago), to), default);

    private async Task<IReadOnlyList<RiderOutDto>> Seen() => (await new GetRidersOutHandler(_riders, _clock).HandleAsync(new GetRidersOutQuery(), default)).Value;

    [Fact]
    public async Task Others_see_the_latest_position_and_where_the_rider_is_heading()
    {
        Assert.True((await Share(27.0, TimeSpan.FromSeconds(20), new DestinationReport(" Mirik Lake ", 26.9, 88.18))).IsSuccess);
        Assert.True((await Share(27.1, TimeSpan.Zero, new DestinationReport("Mirik Lake", 26.9, 88.18))).IsSuccess);

        var rider = Assert.Single(await Seen());
        Assert.Equal(("Asha", 27.1, "Mirik Lake"), (rider.DisplayName, rider.Latitude, rider.DestinationName));
    }

    [Fact]
    public async Task A_late_report_does_not_move_the_rider_back_but_a_new_ride_starts_afresh()
    {
        await Share(27.1, TimeSpan.FromMinutes(1));
        await Share(27.0, TimeSpan.FromMinutes(5));
        Assert.Equal(27.1, Assert.Single(await Seen()).Latitude);

        await Share(26.5, TimeSpan.FromMinutes(5), ride: Guid.NewGuid());
        Assert.Equal(26.5, Assert.Single(await Seen()).Latitude);
    }

    [Fact]
    public async Task A_rider_who_stops_or_falls_silent_is_no_longer_shown()
    {
        await Share(27, TimeSpan.Zero);
        await new StopSharingMyRideHandler(_riders).HandleAsync(new StopSharingMyRideCommand(Asha), default);
        Assert.Empty(await Seen());

        await Share(27, TimeSpan.Zero);
        _clock.Now += RiderOut.ShownFor + TimeSpan.FromMinutes(1);
        Assert.Empty(await Seen());
    }

    [Theory]
    [InlineData(95, 0)]
    [InlineData(27, 60 * 7)]
    public async Task Impossible_or_very_old_positions_are_refused(double lat, int minutesAgo)
    {
        Assert.Equal(TrackingErrors.InvalidPosition, (await Share(lat, TimeSpan.FromMinutes(minutesAgo))).Error);
        Assert.Empty(await Seen());
    }

    private sealed class Riders : IRiderOutRepository
    {
        private readonly List<RiderOut> _items = [];
        public Task<RiderOut?> GetAsync(Guid memberId, CancellationToken ct) => Task.FromResult(_items.SingleOrDefault(r => r.MemberId == memberId));
        public Task<IReadOnlyList<RiderOut>> ListHeardSinceAsync(DateTimeOffset since, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RiderOut>>(_items.Where(r => r.ReceivedAt > since).ToList());
        public void Add(RiderOut rider) => _items.Add(rider);
        public Task DeleteAsync(Guid memberId, CancellationToken ct) { _items.RemoveAll(r => r.MemberId == memberId); return Task.CompletedTask; }
        public Task DeleteSilentSinceAsync(DateTimeOffset since, CancellationToken ct) { _items.RemoveAll(r => r.ReceivedAt <= since); return Task.CompletedTask; }
    }
}
