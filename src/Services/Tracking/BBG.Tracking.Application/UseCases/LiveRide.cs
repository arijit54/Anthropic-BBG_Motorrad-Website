using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Application.Abstractions;

namespace BBG.Tracking.Application.UseCases;

/// <summary>Everything a live map needs on open or after a reconnect. Also the access check for the real-time feed.</summary>
public sealed record GetLiveRideQuery(Guid RideId, Caller Caller) : IQuery<LiveRideDto>;

internal sealed class GetLiveRideHandler(
    IRideRosterProvider rosters, IRideSessionRepository sessions, IRiderPositionRepository positions, ISosAlertRepository alerts)
    : IQueryHandler<GetLiveRideQuery, LiveRideDto>
{
    public async Task<Result<LiveRideDto>> HandleAsync(GetLiveRideQuery query, CancellationToken cancellationToken)
    {
        var roster = await rosters.RequireParticipantAsync(query.RideId, query.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error;
        var r = roster.Value;

        var session = await sessions.GetAsync(query.RideId, cancellationToken);
        var riders = session is { IsLive: true }
            ? (await positions.ListForRideAsync(query.RideId, cancellationToken)).Select(p => p.ToDto(r)).ToList()
            : [];
        var openAlerts = (await alerts.ListUnresolvedForRideAsync(query.RideId, cancellationToken)).Select(a => a.ToDto()).ToList();

        return new LiveRideDto(r.RideId, r.Title, r.LeaderId, r.IsLeader(query.Caller), session?.ToDto(), riders, openAlerts);
    }
}
