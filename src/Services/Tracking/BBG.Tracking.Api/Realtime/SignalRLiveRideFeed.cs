using BBG.Tracking.Application.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace BBG.Tracking.Api.Realtime;

/// <summary>
/// <see cref="ILiveRideFeed"/> over SignalR. Best effort: the change is already committed, so a push
/// failure is logged, never returned to the rider who sent it.
/// </summary>
internal sealed class SignalRLiveRideFeed(IHubContext<TrackingHub, ITrackingClient> hub, ILogger<SignalRLiveRideFeed> logger) : ILiveRideFeed
{
    public Task SessionChangedAsync(RideSessionDto session, CancellationToken cancellationToken) =>
        Push(session.RideId, c => c.SessionChanged(session));

    public Task PositionsChangedAsync(Guid rideId, IReadOnlyList<RiderPositionDto> positions, CancellationToken cancellationToken) =>
        Push(rideId, c => c.PositionsChanged(rideId, positions));

    public Task SosChangedAsync(SosAlertDto alert, CancellationToken cancellationToken) =>
        Push(alert.RideId, c => c.SosChanged(alert));

    private async Task Push(Guid rideId, Func<ITrackingClient, Task> send)
    {
        try
        {
            await send(hub.Clients.Group(TrackingHub.GroupFor(rideId)));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live push for ride {RideId} failed", rideId);
        }
    }
}
