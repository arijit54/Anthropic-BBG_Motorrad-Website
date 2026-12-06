using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public sealed class LiveRideViewTests
{
    private static readonly Guid Ride = Guid.NewGuid(), Leader = Guid.NewGuid(), Asha = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);

    private static LiveRider At(Guid id, string name, double lat, DateTimeOffset when, bool leader = false) =>
        new(id, name, leader, lat, 88.3, 40, 90, 5, when);

    private static SosAlert Alert(string status, DateTimeOffset updated) =>
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), Ride, Asha, "Asha", 22.5, 88.3, "Crash", status, T0, updated, null, null);

    private static LiveRideView View(params LiveRider[] riders) =>
        new(new LiveRide(Ride, "Sikkim run", Leader, false, new LiveSession(Ride, "Live", Leader, T0, null), riders, []));

    [Fact]
    public void A_late_push_never_moves_a_rider_back()
    {
        var view = View(At(Asha, "Asha", 22.50, T0.AddMinutes(5)));

        view.Apply([At(Asha, "Asha", 22.40, T0.AddMinutes(1))]);
        Assert.Equal(22.50, view.Riders.Single().Latitude);

        view.Apply([At(Asha, "Asha", 22.60, T0.AddMinutes(6))]);
        Assert.Equal(22.60, view.Riders.Single().Latitude);
    }

    [Fact]
    public void The_leader_is_listed_first()
    {
        var view = View(At(Asha, "Asha", 22.5, T0), At(Leader, "Zubin", 22.5, T0, leader: true));
        Assert.Equal(Leader, view.Riders[0].MemberId);
    }

    [Fact]
    public void Ending_tracking_clears_positions_like_the_server_does()
    {
        var view = View(At(Asha, "Asha", 22.5, T0));
        view.Apply(new LiveSession(Ride, "Ended", Leader, T0, T0.AddHours(3)));

        Assert.False(view.IsLive);
        Assert.Empty(view.Riders);
    }

    [Fact]
    public void A_resolved_alert_disappears_and_an_older_push_does_not_bring_it_back()
    {
        var view = View();
        view.Apply(Alert("Open", T0));
        Assert.Equal(Asha, view.OpenAlertOf(Asha)?.MemberId);

        view.Apply(Alert("Acknowledged", T0.AddMinutes(1)));
        view.Apply(Alert("Open", T0)); // arrives late
        Assert.Equal("Acknowledged", view.OpenAlerts.Single().Status);

        view.Apply(Alert("Resolved", T0.AddMinutes(2)));
        Assert.Empty(view.OpenAlerts);
    }

    [Fact]
    public void Pushes_for_another_ride_are_ignored()
    {
        var view = View();
        view.Apply(Alert("Open", T0) with { RideId = Guid.NewGuid() });
        Assert.Empty(view.OpenAlerts);
    }

    [Fact]
    public void A_rider_goes_stale_after_two_minutes()
    {
        var rider = At(Asha, "Asha", 22.5, T0);
        Assert.False(LiveRideView.IsStale(rider, T0.AddSeconds(119)));
        Assert.True(LiveRideView.IsStale(rider, T0.AddSeconds(121)));
    }
}
