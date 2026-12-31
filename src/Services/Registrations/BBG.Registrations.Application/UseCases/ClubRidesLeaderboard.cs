using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Application.Abstractions;

namespace BBG.Registrations.Application.UseCases;

/// <summary>Who joined the most club rides, among riders who chose to be on the leaderboard.</summary>
/// <param name="Period">month, year or all.</param>
public sealed record GetClubRidesLeaderboardQuery(Guid ViewerId, string? Period) : IQuery<IReadOnlyList<LeaderboardRowDto>>;

internal sealed class GetClubRidesLeaderboardHandler(IRegistrationReadModel registrations, IMemberDirectory members, TimeProvider clock)
    : IQueryHandler<GetClubRidesLeaderboardQuery, IReadOnlyList<LeaderboardRowDto>>
{
    private const int Shown = 50;
    /// <summary>Months and years turn over where the club rides; India has no daylight saving time.</summary>
    private static readonly TimeSpan ClubTime = new(5, 30, 0);

    public async Task<Result<IReadOnlyList<LeaderboardRowDto>>> HandleAsync(GetClubRidesLeaderboardQuery query, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var here = now.ToOffset(ClubTime);
        DateTimeOffset? from = query.Period switch
        {
            "month" => new DateTimeOffset(here.Year, here.Month, 1, 0, 0, 0, ClubTime).ToUniversalTime(),
            "year" => new DateTimeOffset(here.Year, 1, 1, 0, 0, 0, ClubTime).ToUniversalTime(),
            _ => null
        };

        var joined = await registrations.CountRidesJoinedAsync(from, now, cancellationToken);
        var riders = new List<RiderContact>();
        foreach (var some in joined.Select(j => j.MemberId).Chunk(RosterBatch))
        {
            var answer = await members.GetRidersAsync(some, cancellationToken);
            if (answer.IsFailure) return answer.Error;
            riders.AddRange(answer.Value.Where(r => r.OnLeaderboard));
        }

        var counts = joined.ToDictionary(j => j.MemberId, j => j.Count);
        return Result<IReadOnlyList<LeaderboardRowDto>>.Success([.. riders
            .Select(r => new LeaderboardRowDto(r.Handle, r.FullName, counts[r.Id], r.Id == query.ViewerId))
            .OrderByDescending(r => r.Value).ThenBy(r => r.FullName, StringComparer.CurrentCulture).Take(Shown)]);
    }

    /// <summary>The Members service answers for this many riders at a time.</summary>
    private const int RosterBatch = 200;
}
