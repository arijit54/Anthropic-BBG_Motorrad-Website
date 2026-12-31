using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Tracking;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application.UseCases;

/// <summary>
/// A rider raises SOS. It does NOT require a live session: an emergency is never refused for
/// bookkeeping reasons. The alert is stored and the SosRaised event enqueued in one transaction
/// (outbox), so the notification is sent even if the broker is down at that moment.
/// </summary>
/// <param name="AlertId">The phone's own id for this SOS. A phone in and out of signal may send it several times.</param>
/// <param name="PressedAt">When the rider pressed it, which can be long before the phone found signal.</param>
public sealed record RaiseSosCommand(
    Guid RideId, Caller Caller, double? Latitude, double? Longitude, string? Message,
    Guid? AlertId = null, DateTimeOffset? PressedAt = null) : ICommand<SosAlertDto>;

internal sealed class RaiseSosHandler(
    IRideRosterProvider rosters, ISosAlertRepository alerts, IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<RaiseSosCommand, SosAlertDto>
{
    public async Task<Result<SosAlertDto>> HandleAsync(RaiseSosCommand command, CancellationToken cancellationToken)
    {
        GeoPoint? location = null;
        if (command is { Latitude: { } lat, Longitude: { } lon })
        {
            var point = GeoPoint.Create(lat, lon);
            if (point.IsFailure) return point.Error;
            location = point.Value;
        }

        var roster = await rosters.RequireParticipantAsync(command.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error;

        var now = clock.GetUtcNow();
        var alertId = command.AlertId;
        if (alertId is { } id && await alerts.GetAsync(id, cancellationToken) is { } known)
        {
            // This very SOS already arrived (its reply was lost on the way). Never raise it again, least of all once closed.
            if (known.MemberId == command.Caller.Id && known.RideId == command.RideId && known.IsResolved) return known.ToDto();
            alertId = null;
        }

        var alert = await alerts.FindUnresolvedAsync(command.RideId, command.Caller.Id, cancellationToken);
        bool ring;
        if (alert is not null)
        {
            // Pressed again: update the open alert. Responders already know, unless that was a while ago.
            var refreshed = alert.Refresh(location, command.Message, now, command.PressedAt);
            if (refreshed.IsFailure) return refreshed.Error;
            ring = refreshed.Value;
        }
        else
        {
            var raised = SosAlert.Raise(command.RideId, command.Caller.Id, command.Caller.Name, location, command.Message, now, alertId, command.PressedAt);
            if (raised.IsFailure) return raised.Error;
            alert = raised.Value;
            alerts.Add(alert);
            ring = true;
        }

        if (ring)
        {
            var r = roster.Value;
            outbox.Enqueue(new SosRaised(alert.Id, r.RideId, r.Title, alert.MemberId, alert.MemberName,
                alert.Latitude, alert.Longitude, alert.Message, alert.RaisedAt, r.EveryoneExcept(alert.MemberId), alert.PressedAt));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feed.SosChangedAsync(alert.ToDto(), cancellationToken);
        return alert.ToDto();
    }
}

public sealed record AcknowledgeSosCommand(Guid AlertId, Caller Caller) : ICommand<SosAlertDto>;

internal sealed class AcknowledgeSosHandler(
    IRideRosterProvider rosters, ISosAlertRepository alerts, IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<AcknowledgeSosCommand, SosAlertDto>
{
    public async Task<Result<SosAlertDto>> HandleAsync(AcknowledgeSosCommand command, CancellationToken cancellationToken)
    {
        var alert = await alerts.GetAsync(command.AlertId, cancellationToken);
        if (alert is null) return TrackingErrors.AlertNotFound;

        var roster = await rosters.RequireParticipantAsync(alert.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error.Type == ErrorType.Forbidden ? TrackingErrors.AlertNotFound : roster.Error;

        var wasOpen = alert.Status == SosStatus.Open;
        var acknowledged = alert.Acknowledge(command.Caller.Id, command.Caller.Name, clock.GetUtcNow());
        if (acknowledged.IsFailure) return acknowledged.Error;

        if (wasOpen)
        {
            var r = roster.Value;
            outbox.Enqueue(new SosAcknowledged(alert.Id, r.RideId, r.Title, alert.MemberId, alert.MemberName,
                command.Caller.Name, r.EveryoneExcept(alert.MemberId)));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feed.SosChangedAsync(alert.ToDto(), cancellationToken);
        return alert.ToDto();
    }
}

public sealed record ResolveSosCommand(Guid AlertId, Caller Caller) : ICommand<SosAlertDto>;

internal sealed class ResolveSosHandler(
    IRideRosterProvider rosters, ISosAlertRepository alerts, IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<ResolveSosCommand, SosAlertDto>
{
    public async Task<Result<SosAlertDto>> HandleAsync(ResolveSosCommand command, CancellationToken cancellationToken)
    {
        var alert = await alerts.GetAsync(command.AlertId, cancellationToken);
        if (alert is null) return TrackingErrors.AlertNotFound;

        var roster = await rosters.RequireParticipantAsync(alert.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error.Type == ErrorType.Forbidden ? TrackingErrors.AlertNotFound : roster.Error;

        var wasResolved = alert.IsResolved;
        var resolved = alert.Resolve(command.Caller.Id, command.Caller.Name, roster.Value.IsLeader(command.Caller), clock.GetUtcNow());
        if (resolved.IsFailure) return resolved.Error;

        if (!wasResolved)
        {
            var r = roster.Value;
            outbox.Enqueue(new SosResolved(alert.Id, r.RideId, r.Title, alert.MemberId, alert.MemberName,
                command.Caller.Name, ResolvedByRider: command.Caller.Id == alert.MemberId, r.EveryoneExcept(alert.MemberId)));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feed.SosChangedAsync(alert.ToDto(), cancellationToken);
        return alert.ToDto();
    }
}
