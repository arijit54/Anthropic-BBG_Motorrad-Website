using BBG.Rides.Domain;
using BBG.Testing;

namespace BBG.Rides.UnitTests;

public class RideTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 3, 1);

    internal static Ride NewRide(int capacity = 2, DateTimeOffset? startsAt = null) =>
        Ride.Schedule(new RideDetails("Sunrise to the hills", null, "Fuel station, NH48", "Nandi Hills",
            startsAt ?? Clock.Now.AddDays(7), 120, capacity, RideDifficulty.Easy), Guid.NewGuid(), Clock.Now).Value;

    [Fact]
    public void Schedule_rejects_a_start_in_the_past()
    {
        var result = Ride.Schedule(new RideDetails("Night ride", null, "A", "B", Clock.Now.AddMinutes(-1), 50, 10, RideDifficulty.Easy), Guid.NewGuid(), Clock.Now);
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
        var result = Ride.Schedule(new RideDetails("Ride", null, "A", "B", Clock.Now.AddDays(1), 50, capacity, RideDifficulty.Easy), Guid.NewGuid(), Clock.Now);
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
    public void ReserveSeat_fails_when_full()
    {
        var ride = NewRide(capacity: 1);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now);
        Assert.Equal(RideErrors.Full, ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), Clock.Now).Error);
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
    public void Cancel_requires_a_reason()
    {
        Assert.Equal(RideErrors.CancellationReasonRequired, NewRide().Cancel(" ").Error);
    }
}
