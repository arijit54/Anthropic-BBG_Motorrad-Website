using BBG.BuildingBlocks.Common.Results;
using BBG.Contracts.Registrations;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Application.UseCases;
using BBG.Registrations.Domain;
using BBG.Testing;

namespace BBG.Registrations.UnitTests;

public class SubmitRegistrationTests
{
    private sealed class InMemoryRegistrations : IRegistrationRepository
    {
        public List<RideRegistration> Items { get; } = [];
        public Task<RideRegistration?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(r => r.Id == id));
        public Task<bool> HasActiveRegistrationAsync(Guid rideId, Guid memberId, CancellationToken ct) =>
            Task.FromResult(Items.Any(r => r.RideId == rideId && r.MemberId == memberId && r.IsActive));
        public Task<IReadOnlyList<RideRegistration>> ListActiveForRideAsync(Guid rideId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RideRegistration>>(Items.Where(r => r.RideId == rideId && r.IsActive).ToList());
        public Task<IReadOnlyList<RideRegistration>> ListActiveForMemberAsync(Guid memberId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RideRegistration>>(Items.Where(r => r.MemberId == memberId && r.IsActive).ToList());
        public void Add(RideRegistration registration) => Items.Add(registration);
    }

    private sealed class StubRides(Result<RideSnapshot?> result) : IRideCatalog
    {
        public Task<Result<RideSnapshot?>> FindRideAsync(Guid rideId, CancellationToken ct) => Task.FromResult(result);
    }

    private sealed class StubMembers(Result<bool> result) : IMemberDirectory
    {
        public Task<Result<bool>> HasProfileAsync(Guid memberId, CancellationToken ct) => Task.FromResult(result);
        public Task<Result<IReadOnlyList<RiderContact>>> GetRidersAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct) =>
            Task.FromResult(Result<IReadOnlyList<RiderContact>>.Success([]));
    }

    private readonly FixedClock _clock = FixedClock.At(2026, 3, 1);
    private readonly InMemoryRegistrations _registrations = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly CountingUnitOfWork _uow = new();

    private RideSnapshot OpenRide(int seats = 5) => new(Guid.NewGuid(), "Western Ghats loop", _clock.Now.AddDays(5), true, seats);

    private SubmitRegistrationHandler Handler(Result<RideSnapshot?> ride, Result<bool>? hasProfile = null) =>
        new(_registrations, new StubRides(ride), new StubMembers(hasProfile ?? true), _outbox, _uow, _clock);

    [Fact]
    public async Task Accepts_as_pending_and_enqueues_the_submitted_event()
    {
        var ride = OpenRide();
        var memberId = Guid.NewGuid();

        var result = await Handler(ride).HandleAsync(new SubmitRegistrationCommand(ride.Id, memberId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Pending", result.Value.Status);
        var e = _outbox.Single<RideRegistrationSubmitted>();
        Assert.Equal((result.Value.Id, ride.Id, memberId), (e.RegistrationId, e.RideId, e.MemberId));
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Requires_a_member_profile()
    {
        var ride = OpenRide();
        var result = await Handler(ride, hasProfile: false).HandleAsync(new SubmitRegistrationCommand(ride.Id, Guid.NewGuid()), CancellationToken.None);
        Assert.Equal(RegistrationErrors.ProfileRequired, result.Error);
        Assert.Empty(_outbox.Events);
    }

    [Fact]
    public async Task Accepts_a_request_for_a_full_ride_so_the_rider_can_join_the_waitlist()
    {
        var full = OpenRide(seats: 0);
        var result = await Handler(full).HandleAsync(new SubmitRegistrationCommand(full.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal("Pending", result.Value.Status);
        Assert.Single(_outbox.Events.OfType<RideRegistrationSubmitted>());
    }

    [Fact]
    public async Task Fails_fast_when_the_ride_is_missing()
    {
        Assert.Equal(RegistrationErrors.RideNotFound,
            (await Handler(Result<RideSnapshot?>.Success(null)).HandleAsync(new SubmitRegistrationCommand(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task Surfaces_a_dependency_outage_without_persisting_anything()
    {
        var outage = RegistrationErrors.DependencyUnavailable("rides");
        var result = await Handler(Result<RideSnapshot?>.Failure(outage)).HandleAsync(new SubmitRegistrationCommand(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(ErrorType.Unavailable, result.Error.Type);
        Assert.Empty(_registrations.Items);
        Assert.Equal(0, _uow.Commits);
    }

    [Fact]
    public async Task Rejects_a_second_active_registration_for_the_same_ride()
    {
        var ride = OpenRide();
        var memberId = Guid.NewGuid();
        await Handler(ride).HandleAsync(new SubmitRegistrationCommand(ride.Id, memberId), CancellationToken.None);

        var second = await Handler(ride).HandleAsync(new SubmitRegistrationCommand(ride.Id, memberId), CancellationToken.None);
        Assert.Equal(RegistrationErrors.AlreadyRegistered, second.Error);
    }

    [Fact]
    public async Task A_deleted_account_gives_up_its_seats_through_the_usual_cancellation()
    {
        var memberId = Guid.NewGuid();
        var mine = RideRegistration.Submit(Guid.NewGuid(), memberId, "Spiti", _clock.Now.AddDays(9), _clock.Now);
        var alsoMine = RideRegistration.Submit(Guid.NewGuid(), memberId, "Sikkim", _clock.Now.AddDays(20), _clock.Now);
        var someoneElses = RideRegistration.Submit(mine.RideId, Guid.NewGuid(), "Spiti", _clock.Now.AddDays(9), _clock.Now);
        _registrations.Items.AddRange([mine, alsoMine, someoneElses]);

        var handler = new EraseMemberDataHandler(_registrations, _outbox, _uow, _clock);
        Assert.True((await handler.HandleAsync(new EraseMemberDataCommand(memberId), CancellationToken.None)).IsSuccess);

        Assert.False(mine.IsActive);
        Assert.False(alsoMine.IsActive);
        Assert.True(someoneElses.IsActive);
        Assert.Equal(2, _outbox.Events.OfType<RideRegistrationCancelled>().Count());

        // Repeating it (a retried deletion) changes nothing more.
        await handler.HandleAsync(new EraseMemberDataCommand(memberId), CancellationToken.None);
        Assert.Equal(2, _outbox.Events.OfType<RideRegistrationCancelled>().Count());
    }
}
