using BBG.Contracts.Registrations;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.IntegrationEvents;
using BBG.Rides.Domain;
using BBG.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.Rides.UnitTests;

public class RegistrationSagaTests
{
    private sealed class InMemoryRides : IRideRepository
    {
        public Dictionary<Guid, Ride> Store { get; } = new();
        public Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken) => Task.FromResult(Store.GetValueOrDefault(rideId));
        public void Add(Ride ride) => Store[ride.Id] = ride;
    }

    private readonly InMemoryRides _rides = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly CountingUnitOfWork _uow = new();
    private readonly FixedClock _clock = FixedClock.At(2026, 3, 1);

    private RideRegistrationSubmittedHandler Handler() =>
        new(_rides, _outbox, _uow, _clock, NullLogger<RideRegistrationSubmittedHandler>.Instance);

    [Fact]
    public async Task Confirms_when_a_seat_is_available()
    {
        var ride = RideTests.NewRide(capacity: 1);
        _rides.Add(ride);
        var submitted = new RideRegistrationSubmitted(Guid.NewGuid(), ride.Id, Guid.NewGuid());

        await Handler().HandleAsync(submitted, CancellationToken.None);

        var confirmed = _outbox.Single<RideRegistrationConfirmed>();
        Assert.Equal(submitted.RegistrationId, confirmed.RegistrationId);
        Assert.Equal(0, ride.SeatsAvailable);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Rejects_when_the_ride_is_full()
    {
        var ride = RideTests.NewRide(capacity: 1);
        ride.ReserveSeat(Guid.NewGuid(), Guid.NewGuid(), _clock.Now);
        _rides.Add(ride);

        await Handler().HandleAsync(new RideRegistrationSubmitted(Guid.NewGuid(), ride.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(RideErrors.Full.Message, _outbox.Single<RideRegistrationRejected>().Reason);
        Assert.Empty(_outbox.Events.OfType<RideRegistrationConfirmed>());
    }

    [Fact]
    public async Task Rejects_when_the_ride_does_not_exist()
    {
        await Handler().HandleAsync(new RideRegistrationSubmitted(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);
        Assert.Single(_outbox.Events.OfType<RideRegistrationRejected>());
    }

    [Fact]
    public async Task Redelivered_submission_confirms_again_without_taking_a_second_seat()
    {
        var ride = RideTests.NewRide(capacity: 3);
        _rides.Add(ride);
        var submitted = new RideRegistrationSubmitted(Guid.NewGuid(), ride.Id, Guid.NewGuid());

        await Handler().HandleAsync(submitted, CancellationToken.None);
        await Handler().HandleAsync(submitted, CancellationToken.None);

        Assert.Equal(2, _outbox.Events.OfType<RideRegistrationConfirmed>().Count());
        Assert.Equal(1, ride.ReservedSeats);
    }

    [Fact]
    public async Task Cancellation_releases_the_seat()
    {
        var ride = RideTests.NewRide(capacity: 1);
        _rides.Add(ride);
        var registrationId = Guid.NewGuid();
        ride.ReserveSeat(registrationId, Guid.NewGuid(), _clock.Now);

        await new RideRegistrationCancelledHandler(_rides, _uow)
            .HandleAsync(new RideRegistrationCancelled(registrationId, ride.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(1, ride.SeatsAvailable);
    }
}
