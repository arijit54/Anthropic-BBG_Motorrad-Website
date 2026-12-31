using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Application.UseCases;
using BBG.Registrations.Domain;

namespace BBG.Registrations.UnitTests;

public class RideRosterTests
{
    private static readonly Guid RideId = Guid.NewGuid();
    private static readonly Guid Leader = Guid.NewGuid();
    private static readonly Guid Asha = Guid.NewGuid(), Dev = Guid.NewGuid(), Meera = Guid.NewGuid(), Outsider = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 6, 0, 0, TimeSpan.Zero);

    private sealed class Entries(params RosterEntry[] entries) : IRegistrationReadModel
    {
        public Task<IReadOnlyList<RosterEntry>> ListActiveForRideAsync(Guid rideId, CancellationToken ct) => Task.FromResult<IReadOnlyList<RosterEntry>>(entries);
        public Task<RegistrationDto?> GetForMemberAsync(Guid registrationId, Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<RegistrationDto>> ListForMemberAsync(Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListConfirmedMemberIdsAsync(Guid rideId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<RidesJoined>> CountRidesJoinedAsync(DateTimeOffset? from, DateTimeOffset until, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Rides : IRideCatalog
    {
        public Task<Result<RideSnapshot?>> FindRideAsync(Guid rideId, CancellationToken ct) =>
            Task.FromResult(Result<RideSnapshot?>.Success(new RideSnapshot(rideId, "Sunrise to Taki", T0.AddDays(5), true, 3, Leader)));
    }

    private sealed class Members : IMemberDirectory
    {
        public List<Guid> AskedFor { get; } = [];
        public Task<Result<bool>> HasProfileAsync(Guid memberId, CancellationToken ct) => Task.FromResult(Result<bool>.Success(true));
        public Task<Result<IReadOnlyList<RiderContact>>> GetRidersAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        {
            AskedFor.AddRange(ids);
            var all = new[]
            {
                new RiderContact(Asha, "Asha Rao", "Kolkata", "asha-rao", "+91 98450 00001"),
                new RiderContact(Dev, "Dev Malhotra", null, "throttle-dev", "+91 98450 00002"),
                new RiderContact(Meera, "Meera Lepcha", "Gangtok", "meera-l", "+91 98450 00003"),
            };
            return Task.FromResult(Result<IReadOnlyList<RiderContact>>.Success(all.Where(c => ids.Contains(c.Id)).ToList()));
        }
    }

    private static readonly Entries Ride = new(
        new RosterEntry(Meera, RegistrationStatus.Waitlisted, 1, T0.AddHours(3)),
        new RosterEntry(Dev, RegistrationStatus.Confirmed, 0, T0.AddHours(2)),
        new RosterEntry(Asha, RegistrationStatus.Confirmed, 0, T0.AddHours(1)));

    private static Task<Result<RideRosterDto>> Ask(Guid viewer, bool isAdmin = false, Members? members = null) =>
        new GetRideRosterHandler(Ride, new Rides(), members ?? new Members()).HandleAsync(new GetRideRosterQuery(RideId, viewer, isAdmin), CancellationToken.None);

    [Fact]
    public async Task The_rides_captain_sees_everyone_with_status_and_phone()
    {
        var roster = (await Ask(Leader)).Value;
        Assert.True(roster.AsCaptain);
        Assert.Equal(["Asha Rao", "Dev Malhotra", "Meera Lepcha"], roster.Riders.Select(r => r.FullName));
        Assert.Equal("Waitlisted", roster.Riders[2].Status);
        Assert.Equal(1, roster.Riders[2].WaitlistPosition);
        Assert.All(roster.Riders, r => Assert.NotNull(r.PhoneNumber));
        Assert.Equal(1, roster.WaitlistCount);
    }

    [Fact]
    public async Task Club_captains_see_every_ride_list() => Assert.True((await Ask(Outsider, isAdmin: true)).Value.AsCaptain);

    [Fact]
    public async Task A_registered_rider_sees_the_confirmed_riders_without_phone_numbers()
    {
        var members = new Members();
        var roster = (await Ask(Asha, members: members)).Value;

        Assert.False(roster.AsCaptain);
        Assert.Equal(["Asha Rao", "Dev Malhotra"], roster.Riders.Select(r => r.FullName));
        Assert.True(roster.Riders[0].IsYou);
        Assert.All(roster.Riders, r => Assert.Null(r.PhoneNumber));
        Assert.Equal(1, roster.WaitlistCount);
        Assert.DoesNotContain(Meera, members.AskedFor);
    }

    [Fact]
    public async Task A_rider_on_the_waitlist_also_sees_who_is_riding()
    {
        var roster = (await Ask(Meera)).Value;
        Assert.Equal(["Asha Rao", "Dev Malhotra"], roster.Riders.Select(r => r.FullName));
    }

    [Fact]
    public async Task Anyone_else_is_refused() => Assert.Equal(RegistrationErrors.RosterForbidden, (await Ask(Outsider)).Error);
}
