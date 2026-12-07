using BBG.Contracts.Registrations;
using BBG.Contracts.Rides;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using BBG.Rides.Domain;
using BBG.Testing;

namespace BBG.Rides.UnitTests;

public class RoutePlanningTests
{
    private sealed class FakeRouter(RoadRoute? answer) : IRoadRouter
    {
        public int Calls { get; private set; }
        public Task<RoadRoute?> RouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(answer);
        }
    }

    private sealed class InMemoryRides : IRideRepository
    {
        public Dictionary<Guid, Ride> Store { get; } = new();
        public Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken) => Task.FromResult(Store.GetValueOrDefault(rideId));
        public void Add(Ride ride) => Store[ride.Id] = ride;
    }

    private static readonly FixedClock Clock = FixedClock.At(2026, 3, 1);

    private static readonly RouteStopDto Kolkata = new("Kolkata", 22.5726, 88.3639);
    private static readonly RouteStopDto Kolaghat = new("Kolaghat", 22.4333, 87.8667);
    private static readonly RouteStopDto Digha = new("Digha", 21.6266, 87.5074);

    [Fact]
    public async Task Measures_along_the_roads_when_the_router_answers()
    {
        var router = new FakeRouter(new RoadRoute(184.4, 230, "_p~iF~ps|U", [62.1, 122.3]));

        var plan = (await new PreviewRouteHandler(new RoutePlanning(router)).HandleAsync(
            new PreviewRouteQuery([Kolkata, Kolaghat, Digha]), CancellationToken.None)).Value;

        Assert.Equal(184.4, plan.DistanceKm);
        Assert.Equal(230, plan.DurationMinutes);
        Assert.Equal("Road", plan.Source);
        Assert.Equal([62.1, 122.3], plan.LegsKm);
    }

    [Fact]
    public async Task Falls_back_to_straight_lines_through_every_stop_when_the_router_is_unavailable()
    {
        var plan = (await new PreviewRouteHandler(new RoutePlanning(new FakeRouter(null))).HandleAsync(
            new PreviewRouteQuery([Kolkata, Kolaghat, Digha]), CancellationToken.None)).Value;

        Assert.Equal("StraightLine", plan.Source);
        Assert.Null(plan.Geometry);
        Assert.Equal(2, plan.LegsKm.Count);
        Assert.Equal(Math.Round(plan.LegsKm.Sum(), 1), plan.DistanceKm, 1);
        Assert.True(plan.DistanceKm > 137.3); // longer than going straight to Digha
    }

    [Fact]
    public async Task Refuses_a_route_without_a_finish()
    {
        var result = await new RoutePlanning(new FakeRouter(null)).PlanAsync([Kolkata], CancellationToken.None);
        Assert.Equal(RideErrors.InvalidStopCount, result.Error);
    }

    [Fact]
    public async Task Scheduling_measures_the_distance_from_the_stops()
    {
        var rides = new InMemoryRides();
        var outbox = new RecordingOutbox();
        var handler = new ScheduleRideHandler(rides, new RoutePlanning(new FakeRouter(new RoadRoute(184.4, 230, null, [62.1, 122.3]))),
            outbox, new CountingUnitOfWork(), Clock);

        var id = (await handler.HandleAsync(new ScheduleRideCommand(
            new RideDetails("Sea breeze", null, Clock.Now.AddDays(5), 20, RideDifficulty.Moderate),
            [Kolkata, Kolaghat, Digha], Guid.NewGuid()), CancellationToken.None)).Value;

        var ride = rides.Store[id];
        Assert.Equal(184, ride.DistanceKm);
        Assert.Equal("Kolkata", ride.MeetingPoint);
        Assert.Equal("Digha", ride.Destination);
        Assert.Equal("Digha", outbox.Single<RideScheduled>().Destination);
    }

    [Fact]
    public async Task Updating_tells_the_riders_holding_seats_what_changed()
    {
        var rides = new InMemoryRides();
        var ride = RideTests.NewRide(capacity: 5);
        var memberId = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), memberId, Clock.Now);
        rides.Add(ride);
        var outbox = new RecordingOutbox();
        var router = new FakeRouter(new RoadRoute(190, 240, null, [62, 128]));

        var result = await new UpdateRideHandler(rides, new RoutePlanning(router), outbox, new CountingUnitOfWork(), Clock)
            .HandleAsync(new UpdateRideCommand(ride.Id, RideTests.Details(ride.StartsAt, capacity: 5), [Kolkata, Kolaghat, Digha]),
                CancellationToken.None);

        Assert.True(result.IsSuccess);
        var updated = outbox.Single<RideUpdated>();
        Assert.Equal([RideUpdatedChanges.Route], updated.Changes);
        Assert.Equal([memberId], updated.AffectedMemberIds);
        Assert.Equal(190, updated.DistanceKm);
    }

    [Fact]
    public async Task Adding_seats_confirms_riders_on_the_waitlist()
    {
        var rides = new InMemoryRides();
        var ride = RideTests.NewRide(capacity: 1);
        var seated = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), seated, Clock.Now);
        var waiting = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), waiting, Clock.Now);
        rides.Add(ride);
        var outbox = new RecordingOutbox();
        var same = ride.Stops.Select(s => new RouteStopDto(s.Name, s.Latitude, s.Longitude)).ToList();

        await new UpdateRideHandler(rides, new RoutePlanning(new FakeRouter(null)), outbox, new CountingUnitOfWork(), Clock)
            .HandleAsync(new UpdateRideCommand(ride.Id, RideTests.Details(ride.StartsAt, capacity: 3), same), CancellationToken.None);

        Assert.Equal([seated, waiting], outbox.Single<RideUpdated>().AffectedMemberIds);
        Assert.Equal(waiting, outbox.Single<RideRegistrationConfirmed>().MemberId);
        Assert.Equal((1, 0), (ride.SeatsAvailable, ride.WaitlistCount));
    }

    [Fact]
    public async Task Renaming_a_stop_keeps_the_measured_road_route_without_asking_the_router()
    {
        var rides = new InMemoryRides();
        var ride = RideTests.NewRide(capacity: 5);
        rides.Add(ride);
        var router = new FakeRouter(null);
        var renamed = ride.Stops.Select((s, i) => new RouteStopDto(i == 0 ? "Fuel station, gate 2" : s.Name, s.Latitude, s.Longitude)).ToList();

        await new UpdateRideHandler(rides, new RoutePlanning(router), new RecordingOutbox(), new CountingUnitOfWork(), Clock)
            .HandleAsync(new UpdateRideCommand(ride.Id, RideTests.Details(ride.StartsAt, capacity: 5), renamed), CancellationToken.None);

        Assert.Equal(0, router.Calls);
        Assert.Equal(RouteSource.Road, ride.RouteSource);
        Assert.Equal(120, ride.DistanceKm);
        Assert.Equal("Fuel station, gate 2", ride.MeetingPoint);
    }

    [Fact]
    public async Task An_update_that_changes_nothing_sends_nothing()
    {
        var rides = new InMemoryRides();
        var ride = RideTests.NewRide(capacity: 5);
        rides.Add(ride);
        var outbox = new RecordingOutbox();
        var same = ride.Stops.Select(s => new RouteStopDto(s.Name, s.Latitude, s.Longitude)).ToList();

        await new UpdateRideHandler(rides, new RoutePlanning(new FakeRouter(null)), outbox, new CountingUnitOfWork(), Clock)
            .HandleAsync(new UpdateRideCommand(ride.Id, RideTests.Details(ride.StartsAt, capacity: 5), same), CancellationToken.None);

        Assert.Empty(outbox.Events);
    }

    [Fact]
    public async Task Marking_a_stop_as_a_fuel_stop_keeps_the_measured_route_and_tells_riders()
    {
        var rides = new InMemoryRides();
        var ride = RideTests.NewRide(capacity: 5);
        var memberId = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), memberId, Clock.Now);
        rides.Add(ride);
        var router = new FakeRouter(null);
        var outbox = new RecordingOutbox();
        var typed = ride.Stops.Select((s, i) => new RouteStopDto(s.Name, s.Latitude, s.Longitude, i == 1 ? StopKind.Overnight : StopKind.Fuel)).ToList();

        await new UpdateRideHandler(rides, new RoutePlanning(router), outbox, new CountingUnitOfWork(), Clock)
            .HandleAsync(new UpdateRideCommand(ride.Id, RideTests.Details(ride.StartsAt, capacity: 5), typed), CancellationToken.None);

        Assert.Equal(0, router.Calls);
        Assert.Equal([StopKind.Fuel, StopKind.Overnight], ride.Stops.Select(s => s.Kind));
        Assert.Equal(120, ride.DistanceKm);
        Assert.Equal([RideUpdatedChanges.Route], outbox.Single<RideUpdated>().Changes);
    }
}
