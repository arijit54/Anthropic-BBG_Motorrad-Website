using BBG.BuildingBlocks.Common.Results;

namespace BBG.Tracking.Domain;

public enum SosStatus
{
    /// <summary>Raised; nobody has responded yet.</summary>
    Open,
    /// <summary>At least one rider or the leader is responding.</summary>
    Acknowledged,
    Resolved
}

/// <summary>
/// A rider's emergency call on a ride. Open → Acknowledged → Resolved, or Open → Resolved.
/// Pressing SOS again while an alert is unresolved updates that alert instead of creating a new one; if it has been
/// quiet for a while it opens afresh, so an old alert nobody closed never swallows a new emergency.
/// </summary>
public sealed class SosAlert
{
    public const int MaxMessageLength = 280;
    public static readonly TimeSpan RingAgainAfter = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan DelayWorthTelling = TimeSpan.FromMinutes(1);

    private SosAlert() { } // EF Core

    public Guid Id { get; private set; }
    public Guid RideId { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberName { get; private set; } = string.Empty;
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? Message { get; private set; }
    public SosStatus Status { get; private set; }
    /// <summary>When the club heard about it.</summary>
    public DateTimeOffset RaisedAt { get; private set; }
    /// <summary>When the rider pressed SOS, if the phone had to wait for signal before it could be sent.</summary>
    public DateTimeOffset? PressedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid? AcknowledgedBy { get; private set; }
    public string? AcknowledgedByName { get; private set; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public Guid? ResolvedBy { get; private set; }
    public string? ResolvedByName { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool IsResolved => Status == SosStatus.Resolved;

    /// <param name="id">Chosen by the phone, so sending the same SOS again after a lost reply is recognised.</param>
    public static Result<SosAlert> Raise(
        Guid rideId, Guid memberId, string memberName, GeoPoint? location, string? message, DateTimeOffset now,
        Guid? id = null, DateTimeOffset? pressedAt = null)
    {
        var validated = ValidateMessage(message);
        if (validated.IsFailure) return validated.Error;

        return new SosAlert
        {
            Id = id is { } chosen && chosen != Guid.Empty ? chosen : Guid.NewGuid(),
            RideId = rideId,
            MemberId = memberId,
            MemberName = memberName,
            Latitude = location?.Latitude,
            Longitude = location?.Longitude,
            Message = validated.Value,
            Status = SosStatus.Open,
            RaisedAt = now,
            PressedAt = WhenDelayed(pressedAt, now),
            UpdatedAt = now
        };
    }

    /// <summary>The rider pressed SOS again: keep the alert, refresh where they are and what they said.</summary>
    /// <returns><c>true</c> when everyone must be alerted again.</returns>
    public Result<bool> Refresh(GeoPoint? location, string? message, DateTimeOffset now, DateTimeOffset? pressedAt = null)
    {
        var validated = ValidateMessage(message);
        if (validated.IsFailure) return validated.Error;

        if (location is { } point) (Latitude, Longitude) = (point.Latitude, point.Longitude);
        Message = validated.Value ?? Message;
        var again = now - UpdatedAt >= RingAgainAfter;
        if (again)
        {
            (Status, RaisedAt, PressedAt) = (SosStatus.Open, now, WhenDelayed(pressedAt, now));
            (AcknowledgedBy, AcknowledgedByName, AcknowledgedAt) = (null, null, null);
        }
        UpdatedAt = now;
        return again;
    }

    /// <summary>Idempotent: the first responder is recorded; later acknowledgements change nothing.</summary>
    public Result Acknowledge(Guid responderId, string responderName, DateTimeOffset now)
    {
        if (responderId == MemberId) return TrackingErrors.CannotAcknowledgeOwnAlert;
        if (Status != SosStatus.Open) return Result.Success();

        Status = SosStatus.Acknowledged;
        AcknowledgedBy = responderId;
        AcknowledgedByName = responderName;
        AcknowledgedAt = now;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Closed by the rider ("I'm safe") or by the ride leader. Idempotent.</summary>
    public Result Resolve(Guid resolverId, string resolverName, bool resolverIsLeader, DateTimeOffset now)
    {
        if (resolverId != MemberId && !resolverIsLeader) return TrackingErrors.NotAllowedToResolve;
        if (IsResolved) return Result.Success();

        Status = SosStatus.Resolved;
        ResolvedBy = resolverId;
        ResolvedByName = resolverName;
        ResolvedAt = now;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Only a real delay is worth telling; a phone clock that runs ahead says nothing.</summary>
    private static DateTimeOffset? WhenDelayed(DateTimeOffset? pressedAt, DateTimeOffset now) =>
        pressedAt is { } at && now - at >= DelayWorthTelling ? at.ToUniversalTime() : null;

    private static Result<string?> ValidateMessage(string? message)
    {
        var trimmed = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        return trimmed is { Length: > MaxMessageLength } ? TrackingErrors.MessageTooLong : Result<string?>.Success(trimmed);
    }
}
