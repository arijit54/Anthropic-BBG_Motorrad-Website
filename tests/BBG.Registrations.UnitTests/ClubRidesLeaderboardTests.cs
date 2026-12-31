using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Application.UseCases;

namespace BBG.Registrations.UnitTests;

public class ClubRidesLeaderboardTests
{
    private static readonly Guid Asha = Guid.NewGuid(), Dev = Guid.NewGuid(), Quiet = Guid.NewGuid();

    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class Joined : IRegistrationReadModel
    {
        public (DateTimeOffset? From, DateTimeOffset Until) Asked { get; private set; }
        public Task<IReadOnlyList<RidesJoined>> CountRidesJoinedAsync(DateTimeOffset? from, DateTimeOffset until, CancellationToken ct)
        {
            Asked = (from, until);
            return Task.FromResult<IReadOnlyList<RidesJoined>>([new(Asha, 2), new(Quiet, 9), new(Dev, 5)]);
        }
        public Task<IReadOnlyList<RosterEntry>> ListActiveForRideAsync(Guid rideId, CancellationToken ct) => throw new NotSupportedException();
        public Task<RegistrationDto?> GetForMemberAsync(Guid registrationId, Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<RegistrationDto>> ListForMemberAsync(Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListConfirmedMemberIdsAsync(Guid rideId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Members : IMemberDirectory
    {
        public Task<Result<bool>> HasProfileAsync(Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<RiderContact>>> GetRidersAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult(Result<IReadOnlyList<RiderContact>>.Success([
                new(Asha, "Asha Rao", null, "asha-rao", "1", true), new(Dev, "Dev Sen", null, "dev", "2", true), new(Quiet, "Quiet Rider", null, "quiet", "3")]));
    }

    [Fact]
    public async Task Only_riders_who_chose_to_be_on_it_are_ranked_and_the_month_starts_in_India()
    {
        var joined = new Joined();
        var now = new DateTimeOffset(2026, 12, 31, 20, 0, 0, TimeSpan.Zero); // already 1 January there
        var rows = (await new GetClubRidesLeaderboardHandler(joined, new Members(), new Clock(now))
            .HandleAsync(new GetClubRidesLeaderboardQuery(Asha, "month"), CancellationToken.None)).Value;

        Assert.Equal([("dev", 5m, false), ("asha-rao", 2m, true)], rows.Select(r => (r.Handle, r.Value, r.Me)));
        Assert.Equal((new DateTimeOffset(2026, 12, 31, 18, 30, 0, TimeSpan.Zero), now), (joined.Asked.From!.Value, joined.Asked.Until));
    }
}
