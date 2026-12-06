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
/// Pressing SOS again while an alert is unresolved updates that alert instead of creating a new one.
/// </summary>
public sealed class SosAlert
{
    public const int MaxMessageLength = 280;

    private SosAlert() { } // EF Core

    public Guid Id { get; private set; }
    public Guid RideId { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberName { get; private set; } = string.Empty;
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? Message { get; private set; }
    public SosStatus Status { get; private set; }
    public DateTimeOffset RaisedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid? AcknowledgedBy { get; private set; }
    public string? AcknowledgedByName { get; private set; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public Guid? ResolvedBy { get; private set; }
    public string? ResolvedByName { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool IsResolved => Status == SosStatus.Resolved;

    public static Result<SosAlert> Raise(Guid rideId, Guid memberId, string memberName, GeoPoint? location, string? message, DateTimeOffset now)
    {
        var validated = ValidateMessage(message);
        if (validated.IsFailure) return validated.Error;

        return new SosAlert
        {
            Id = Guid.NewGuid(),
            RideId = rideId,
            MemberId = memberId,
            MemberName = memberName,
            Latitude = location?.Latitude,
            Longitude = location?.Longitude,
            Message = validated.Value,
            Status = SosStatus.Open,
            RaisedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>The rider pressed SOS again: keep the alert, refresh where they are and what they said.</summary>
    public Result Refresh(GeoPoint? location, string? message, DateTimeOffset now)
    {
        var validated = ValidateMessage(message);
        if (validated.IsFailure) return validated.Error;

        if (location is { } point) (Latitude, Longitude) = (point.Latitude, point.Longitude);
        Message = validated.Value ?? Message;
        UpdatedAt = now;
        return Result.Success();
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

    private static Result<string?> ValidateMessage(string? message)
    {
        var trimmed = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        return trimmed is { Length: > MaxMessageLength } ? TrackingErrors.MessageTooLong : Result<string?>.Success(trimmed);
    }
}
