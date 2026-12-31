using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Tracking;
using BBG.Tracking.Application.Abstractions;

namespace BBG.Tracking.Application.UseCases;

/// <summary>
/// Tells the ride leader about riders on a live ride whose phones have been silent for <paramref name="After"/>. A rider
/// who crashed out of coverage cannot send an SOS; their silence is the only sign. Each silence is told once.
/// </summary>
/// <returns>How many riders were newly found overdue.</returns>
public sealed record FindOverdueRidersCommand(TimeSpan After) : ICommand<int>;

internal sealed class FindOverdueRidersHandler(
    IRideRosterProvider rosters, IRiderPositionRepository positions, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<FindOverdueRidersCommand, int>
{
    /// <summary>Tracking somebody forgot to end the day before is not an emergency.</summary>
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(12);

    public async Task<Result<int>> HandleAsync(FindOverdueRidersCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var found = 0;
        foreach (var ride in (await positions.ListSilentOnLiveRidesAsync(now - GiveUpAfter, now - command.After, cancellationToken)).GroupBy(p => p.RideId))
        {
            // Without the roster nobody can be told: the next round tries again.
            if (await rosters.GetAsync(ride.Key, cancellationToken) is not { IsSuccess: true, Value: { } roster }) continue;

            var riders = ride.ToList();
            foreach (var rider in riders) rider.MarkOverdue(now);
            // The leader looks after the group. When it is the leader who is silent, everyone else must know.
            var recipients = riders.Any(r => r.MemberId == roster.LeaderId)
                ? roster.EveryoneExcept(roster.LeaderId).Where(id => riders.All(r => r.MemberId != id)).ToList()
                : [roster.LeaderId];
            if (recipients.Count > 0)
            {
                outbox.Enqueue(new RidersOverdue(ride.Key, roster.Title, now,
                    riders.Select(r => new OverdueRider(r.MemberId, r.DisplayName, r.ReceivedAt, r.Latitude, r.Longitude)).ToList(), recipients));
            }
            found += riders.Count;
        }
        if (found > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        return found;
    }
}

/// <summary>The rider switched sharing off (or left the live map): from here their silence means nothing.</summary>
public sealed record StopSharingCommand(Guid RideId, Caller Caller) : ICommand;

internal sealed class StopSharingHandler(
    IRideRosterProvider rosters, IRiderPositionRepository positions, IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<StopSharingCommand>
{
    public async Task<Result> HandleAsync(StopSharingCommand command, CancellationToken cancellationToken)
    {
        var roster = await rosters.RequireParticipantAsync(command.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error;

        var position = await positions.GetAsync(command.RideId, command.Caller.Id, cancellationToken);
        if (position is null || !position.StopSharing(clock.GetUtcNow())) return Result.Success();

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feed.PositionsChangedAsync(command.RideId, [position.ToDto(roster.Value)], cancellationToken);
        return Result.Success();
    }
}
