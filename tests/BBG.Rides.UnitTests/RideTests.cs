using BBG.Rides.Domain;
using BBG.Testing;

namespace BBG.Rides.UnitTests;

public class RideTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 3, 1);

    internal static RouteStop Stop(string name, double lat, double lon) => RouteStop.Create(name, lat, lon).Value;

    internal static RideRoute Route(double km = 120, params RouteStop[] stops) =>
        new(stops.Length > 0 ? stops : [Stop("Fuel station, NH48", 13.0359, 77.5970), Stop("Nandi Hills", 13.3702, 77.6835)],
            km, 150, "abc", RouteSource.Road);

    internal static RideDetails Details(DateTimeOffset startsAt, int capacity = 2, string title = "Sunrise to the hills") =>
        new(title, null, startsAt, capacity, RideDifficulty.Easy);

    internal static Ride NewRide(int capacity = 2, DateTimeOffset? startsAt = null) =>
        Ride.Schedule(Details(startsAt ?? Clock.Now.AddDays(7), capacity), Route(), Guid.NewGuid(), Clock.Now).Value;

    [Fact]
    public void Schedule_rejects_a_start_in_the_past()
    {
        var result = Ride.Schedule(Details(Clock.Now.AddMinutes(-1), 10), Route(), Guid.NewGuid(), Clock.Now);
        Assert.Equal(RideErrors.StartInPast, result.Error);
    }

    [Fact]
    public void Schedule_stores_a_local_start_time_as_the_same_moment_in_UTC()
    {
        // A captain in India plans 06:00 IST; PostgreSQL timestamptz only accepts UTC values.
        var ist = new DateTimeOffset(2026, 3, 8, 6, 0, 0, TimeSpan.FromHours(5.5));

        var ride = NewRide(startsAt: ist);

        Assert.Equal(TimeSpan.Zero, ride.StartsAt.Offset);
        Assert.Equal(ist, ride.StartsAt);   // same instant: 00:30 UTC
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Ride.MaxCapacity + 1)]
    public void Schedule_rejects_invalid_capacity(int capacity)
    {
        var result = Ride.Schedule(Details(Clock.Now.AddDays(1), capacity), Route(), Guid.NewGuid(), Clock.Now);
        Assert.Equal(RideErrors.InvalidCapacity, result.Error);
    }

    [Fact]
    public void ReserveSeat_reduces_available_seats()
    {
        var ride = NewRide(capacity: 2);
        Assert.True(ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now).IsSuccess);
        Assert.Equal(1, ride.SeatsAvailable);
        Assert.Equal(1, ride.ReservedSeats);
    }

    [Fact]
    public void ReserveSeat_is_idempotent_for_the_same_registration()
    {
        var ride = NewRide(capacity: 2);
        var registrationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();

        ride.ReserveSeat(registrationId, memberId, Clock.Now);
        var again = ride.ReserveSeat(registrationId, memberId, Clock.Now);

        Assert.True(again.IsSuccess);
        Assert.Equal(1, ride.ReservedSeats);
    }

    [Fact]
    public void ReserveSeat_puts_riders_on_the_waitlist_in_order_when_full()
    {
        var ride = NewRide(capacity: 1);
        Assert.Equal(SeatOutcome.Reserved, ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now).Value);

        var first = ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now).Value;
        var second = ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now.AddMinutes(1)).Value;

        Assert.Equal(SeatOutcome.Waitlisted(1), first);
        Assert.Equal(SeatOutcome.Waitlisted(2), second);
        Assert.Equal(2, ride.WaitlistCount);
        Assert.Equal(1, ride.ReservedSeats);
    }

    [Fact]
    public void A_redelivered_request_keeps_its_place_on_the_waitlist()
    {
        var ride = NewRide(capacity: 1);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        var registrationId = Guid.NewGuid();
        ride.ReserveSeat(registrationId, Guid.NewGuid(), Clock.Now);

        Assert.Equal(SeatOutcome.Waitlisted(1), ride.ReserveSeat(registrationId, Guid.NewGuid(), Clock.Now).Value);
        Assert.Equal(1, ride.WaitlistCount);
    }

    [Fact]
    public void A_full_waitlist_turns_riders_away()
    {
        var ride = NewRide(capacity: 1);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        for (var i = 0; i < Ride.MaxWaitlist; i++) ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);

        Assert.Equal(RideErrors.WaitlistFull, ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now).Error);
    }

    [Fact]
    public void A_waitlisted_member_cannot_queue_twice()
    {
        var ride = NewRide(capacity: 1);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        var memberId = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), memberId, Clock.Now);

        Assert.Equal(RideErrors.AlreadyRegistered, ride.ReserveSeat(Guid.NewGuid(), memberId, Clock.Now).Error);
    }

    [Fact]
    public void A_freed_seat_goes_to_the_first_rider_in_line()
    {
        var ride = NewRide(capacity: 1);
        var holder = Guid.NewGuid();
        ride.ReserveSeat(holder, Guid.NewGuid(), Clock.Now);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        ride.ReserveSeat(second, Guid.NewGuid(), Clock.Now.AddMinutes(2));
        ride.ReserveSeat(first, Guid.NewGuid(), Clock.Now.AddMinutes(1));

        ride.ReleaseSeat(holder);
        var promoted = ride.PromoteWaitlisted(Clock.Now.AddMinutes(3));

        Assert.Equal([first], promoted.Select(p => p.RegistrationId));
        Assert.Contains(ride.Reservations, r => r.RegistrationId == first);
        Assert.Equal(1, ride.PositionOf(second));
        Assert.Equal((0, 1), (ride.SeatsAvailable, ride.WaitlistCount));
    }

    [Fact]
    public void Leaving_the_waitlist_frees_the_place_but_no_seat()
    {
        var ride = NewRide(capacity: 1);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        var waiting = Guid.NewGuid();
        ride.ReserveSeat(waiting, Guid.NewGuid(), Clock.Now);

        Assert.True(ride.ReleaseSeat(waiting));
        Assert.Equal((0, 0), (ride.SeatsAvailable, ride.WaitlistCount));
        Assert.Empty(ride.PromoteWaitlisted(Clock.Now));
    }

    [Fact]
    public void Nobody_is_promoted_once_the_ride_has_started_or_was_cancelled()
    {
        var started = NewRide(capacity: 1, startsAt: Clock.Now.AddHours(1));
        var holder = Guid.NewGuid();
        started.ReserveSeat(holder, Guid.NewGuid(), Clock.Now);
        started.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        started.ReleaseSeat(holder);
        Assert.Empty(started.PromoteWaitlisted(Clock.Now.AddHours(2)));

        var cancelled = NewRide(capacity: 1);
        holder = Guid.NewGuid();
        cancelled.ReserveSeat(holder, Guid.NewGuid(), Clock.Now);
        cancelled.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        cancelled.Cancel("Landslide");
        cancelled.ReleaseSeat(holder);
        Assert.Empty(cancelled.PromoteWaitlisted(Clock.Now));
    }

    [Fact]
    public void RiderIds_include_riders_waiting_for_a_seat()
    {
        var ride = NewRide(capacity: 1);
        var seated = Guid.NewGuid();
        var waiting = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), seated, Clock.Now);
        ride.ReserveSeat(Guid.NewGuid(), waiting, Clock.Now);

        Assert.Equal([seated, waiting], ride.RiderIds);
    }

    [Fact]
    public void ReserveSeat_prevents_a_member_taking_two_seats()
    {
        var ride = NewRide(capacity: 5);
        var memberId = Guid.NewGuid();
        ride.ReserveSeat(Guid.NewGuid(), memberId, Clock.Now);
        Assert.Equal(RideErrors.AlreadyRegistered, ride.ReserveSeat(Guid.NewGuid(), memberId, Clock.Now).Error);
    }

    [Fact]
    public void ReserveSeat_fails_for_cancelled_or_started_rides()
    {
        var cancelled = NewRide();
        cancelled.Cancel("Heavy rain");
        Assert.Equal(RideErrors.Cancelled, cancelled.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now).Error);

        var started = NewRide(startsAt: Clock.Now.AddHours(1));
        Assert.Equal(RideErrors.AlreadyStarted, started.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now.AddHours(2)).Error);
    }

    [Fact]
    public void ReleaseSeat_frees_the_seat_and_is_idempotent()
    {
        var ride = NewRide(capacity: 1);
        var registrationId = Guid.NewGuid();
        ride.ReserveSeat(registrationId, Guid.NewGuid(), Clock.Now);

        Assert.True(ride.ReleaseSeat(registrationId));
        Assert.False(ride.ReleaseSeat(registrationId));
        Assert.Equal(1, ride.SeatsAvailable);
    }

    [Fact]
    public void Schedule_takes_meeting_point_destination_and_distance_from_the_route()
    {
        var stops = new[] { Stop("  Esplanade ", 22.5646, 88.3433), Stop("Kolaghat", 22.4333, 87.8667), Stop("Digha beach", 21.6266, 87.5074) };

        var ride = Ride.Schedule(Details(Clock.Now.AddDays(3)), Route(184.6, stops), Guid.NewGuid(), Clock.Now).Value;

        Assert.Equal("Esplanade", ride.MeetingPoint);
        Assert.Equal("Digha beach", ride.Destination);
        Assert.Equal(185, ride.DistanceKm);
        Assert.Equal(3, ride.Stops.Count);
        Assert.Equal(RouteSource.Road, ride.RouteSource);
        Assert.Equal(150, ride.DurationMinutes);
    }

    [Fact]
    public void Schedule_needs_a_start_and_a_finish()
    {
        var oneStop = Route(10, Stop("Only here", 22.5, 88.3));
        Assert.Equal(RideErrors.InvalidStopCount, Ride.Schedule(Details(Clock.Now.AddDays(1)), oneStop, Guid.NewGuid(), Clock.Now).Error);

    }

    [Fact]
    public void An_expedition_may_have_any_number_of_stops_and_kilometres()
    {
        var allIndia = Route(18_250, Enumerable.Range(0, 120).Select(i => Stop($"Stop {i}", 10 + i * 0.1, 78)).ToArray());
        var ride = Ride.Schedule(Details(Clock.Now.AddDays(1)), allIndia, Guid.NewGuid(), Clock.Now).Value;
        Assert.Equal((120, 18_250), (ride.Stops.Count, ride.DistanceKm));
    }

    [Theory]
    [InlineData(0.4)]
    [InlineData(double.PositiveInfinity)]
    public void Schedule_rejects_a_route_with_no_real_length(double km)
    {
        Assert.Equal(RideErrors.InvalidDistance, Ride.Schedule(Details(Clock.Now.AddDays(1)), Route(km), Guid.NewGuid(), Clock.Now).Error);
    }

    [Theory]
    [InlineData("", 22.5, 88.3)]
    [InlineData("Somewhere", 91, 88.3)]
    [InlineData("Somewhere", 22.5, -181)]
    public void A_stop_needs_a_name_and_a_position_on_the_map(string name, double lat, double lon)
    {
        Assert.True(RouteStop.Create(name, lat, lon).IsFailure);
    }

    [Fact]
    public void Straight_line_distance_follows_every_stop_in_order()
    {
        // Kolkata → Kolaghat → Digha is longer than Kolkata → Digha directly.
        var kolkata = Stop("Kolkata", 22.5726, 88.3639);
        var kolaghat = Stop("Kolaghat", 22.4333, 87.8667);
        var digha = Stop("Digha", 21.6266, 87.5074);

        var direct = GeoMath.PathKm([kolkata, digha]);
        var viaKolaghat = GeoMath.PathKm([kolkata, kolaghat, digha]);

        Assert.InRange(direct, 135, 140);
        Assert.True(viaKolaghat > direct);
        Assert.Equal(GeoMath.HaversineKm(22.5726, 88.3639, 22.4333, 87.8667) + GeoMath.HaversineKm(22.4333, 87.8667, 21.6266, 87.5074), viaKolaghat, 6);
    }

    [Fact]
    public void Update_changes_the_details_and_the_route()
    {
        var ride = NewRide(capacity: 5);
        var newStops = new[] { Stop("Howrah", 22.5958, 88.2636), Stop("Bandel", 22.9200, 88.3800), Stop("Shantiniketan", 23.6800, 87.6800) };

        var result = ride.Update(Details(Clock.Now.AddDays(10), capacity: 8, title: "Poush mela run"), Route(212.2, newStops), Clock.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(RideChanges.Title | RideChanges.StartTime | RideChanges.Capacity | RideChanges.Route, result.Value);
        Assert.Equal("Poush mela run", ride.Title);
        Assert.Equal(8, ride.Capacity);
        Assert.Equal("Howrah", ride.MeetingPoint);
        Assert.Equal("Shantiniketan", ride.Destination);
        Assert.Equal(212, ride.DistanceKm);
        Assert.Equal(["Howrah", "Bandel", "Shantiniketan"], ride.Stops.Select(s => s.Name));
    }

    [Fact]
    public void Update_with_the_same_values_changes_nothing()
    {
        var startsAt = Clock.Now.AddDays(7);
        var ride = NewRide(capacity: 2, startsAt: startsAt);

        Assert.Equal(RideChanges.None, ride.Update(Details(startsAt, capacity: 2), Route(), Clock.Now).Value);
    }

    [Fact]
    public void Update_keeps_the_capacity_at_or_above_the_seats_already_taken()
    {
        var ride = NewRide(capacity: 3);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);

        var result = ride.Update(Details(Clock.Now.AddDays(7), capacity: 1), Route(), Clock.Now);

        Assert.Equal("rides.capacity_below_reserved", result.Error.Code);
        Assert.Equal(3, ride.Capacity);
    }

    [Fact]
    public void Update_is_refused_for_cancelled_or_started_rides()
    {
        var cancelled = NewRide();
        cancelled.Cancel("Cyclone warning");
        Assert.Equal(RideErrors.Cancelled, cancelled.Update(Details(Clock.Now.AddDays(7)), Route(), Clock.Now).Error);

        var started = NewRide(startsAt: Clock.Now.AddHours(1));
        Assert.Equal(RideErrors.AlreadyStarted, started.Update(Details(Clock.Now.AddDays(7)), Route(), Clock.Now.AddHours(2)).Error);
    }

    [Fact]
    public void An_expedition_needs_the_date_riders_are_back()
    {
        var start = Clock.Now.AddDays(20);
        var noEnd = new RideDetails("West Sikkim grand expedition", null, start, 12, RideDifficulty.Challenging, RideCategory.Expedition);
        Assert.Equal(RideErrors.EndRequired, Ride.Schedule(noEnd, Route(), Guid.NewGuid(), Clock.Now).Error);

        var ride = Ride.Schedule(noEnd with { EndsAt = start.AddDays(4), Featured = true }, Route(), Guid.NewGuid(), Clock.Now).Value;
        Assert.Equal(RideCategory.Expedition, ride.Category);
        Assert.Equal(start.AddDays(4), ride.EndsAt);
        Assert.True(ride.IsFeatured);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Ride.MaxDays + 1)]
    public void A_ride_ends_after_it_starts_and_within_the_limit(int days)
    {
        var start = Clock.Now.AddDays(5);
        var details = new RideDetails("Weekend in the Dooars", null, start, 10, RideDifficulty.Moderate, RideCategory.Weekend, start.AddDays(days));
        Assert.Equal(RideErrors.InvalidEnd, Ride.Schedule(details, Route(), Guid.NewGuid(), Clock.Now).Error);
    }

    [Fact]
    public void Moving_the_end_date_counts_as_a_new_schedule()
    {
        var start = Clock.Now.AddDays(5);
        var weekend = new RideDetails("Weekend in the Dooars", null, start, 10, RideDifficulty.Moderate, RideCategory.Weekend, start.AddDays(2));
        var ride = Ride.Schedule(weekend, Route(), Guid.NewGuid(), Clock.Now).Value;

        var changes = ride.Update(weekend with { EndsAt = start.AddDays(3) }, Route(), Clock.Now).Value;

        Assert.Equal(RideChanges.StartTime, changes);
    }

    [Fact]
    public void Cancel_requires_a_reason()
    {
        Assert.Equal(RideErrors.CancellationReasonRequired, NewRide().Cancel(" ").Error);
    }

    [Fact]
    public void A_stop_is_a_plain_waypoint_unless_given_a_kind()
    {
        Assert.Equal(StopKind.Waypoint, RouteStop.Create("Kolaghat", 22.43, 87.87).Value.Kind);
        Assert.Equal(StopKind.Food, RouteStop.Create("Sher-e-Punjab dhaba", 22.43, 87.87, StopKind.Food).Value.Kind);
        Assert.Equal(RideErrors.InvalidStopKind, RouteStop.Create("Kolaghat", 22.43, 87.87, (StopKind)99).Error);
    }
}
