using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Application.UseCases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace BBG.Tracking.Api.Realtime;

/// <summary>Messages the server pushes to everyone watching a ride.</summary>
public interface ITrackingClient
{
    Task SessionChanged(RideSessionDto session);
    Task PositionsChanged(Guid rideId, IReadOnlyList<RiderPositionDto> positions);
    Task SosChanged(SosAlertDto alert);
}

/// <summary>
/// Real-time feed for live rides. It only pushes: riders send positions and SOS over REST, which
/// works through flaky mobile connections, retries and offline queues. A client calls JoinRide
/// with a ride id, gets the current snapshot back, and then receives every change for that ride.
/// </summary>
[Authorize]
public sealed class TrackingHub(IQueryHandler<GetLiveRideQuery, LiveRideDto> liveRide) : Hub<ITrackingClient>
{
    public const string Path = "/api/tracking/hub";

    public static string GroupFor(Guid rideId) => $"ride:{rideId}";

    public async Task<LiveRideDto> JoinRide(Guid rideId)
    {
        // Same access rules as the REST snapshot: only the ride's leader and confirmed riders may watch.
        var snapshot = await liveRide.HandleAsync(new GetLiveRideQuery(rideId, Context.User!.ToCaller()), Context.ConnectionAborted);
        if (snapshot.IsFailure) throw new HubException(snapshot.Error.Message);

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(rideId), Context.ConnectionAborted);
        return snapshot.Value;
    }

    public Task LeaveRide(Guid rideId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupFor(rideId));
}
