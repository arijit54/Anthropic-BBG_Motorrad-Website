using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application.UseCases;

/// <summary>The access rules every use case shares: the ride must exist and the caller must be on it.</summary>
internal static class RosterAccess
{
    public static async Task<Result<RideRoster>> RequireParticipantAsync(this IRideRosterProvider rosters, Guid rideId, Caller caller, CancellationToken ct)
    {
        var roster = await rosters.GetAsync(rideId, ct);
        if (roster.IsFailure) return roster.Error;
        if (roster.Value is not { } r) return TrackingErrors.RideNotFound;
        return r.IsParticipant(caller) ? r : TrackingErrors.NotOnRide;
    }

    public static async Task<Result<RideRoster>> RequireLeaderAsync(this IRideRosterProvider rosters, Guid rideId, Caller caller, CancellationToken ct)
    {
        var roster = await rosters.GetAsync(rideId, ct);
        if (roster.IsFailure) return roster.Error;
        if (roster.Value is not { } r) return TrackingErrors.RideNotFound;
        return r.IsLeader(caller) ? r : TrackingErrors.NotLeader;
    }
}
