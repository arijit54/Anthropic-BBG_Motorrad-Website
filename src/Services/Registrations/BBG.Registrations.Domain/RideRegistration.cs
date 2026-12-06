using BBG.BuildingBlocks.Common.Results;

namespace BBG.Registrations.Domain;

public enum RegistrationStatus
{
    /// <summary>Accepted by this service; waiting for the Rides service to reserve a seat.</summary>
    Pending,
    Confirmed,
    Rejected,
    Cancelled
}

/// <summary>
/// State machine for one member's request to join one ride:
/// Pending → Confirmed | Rejected; Pending/Confirmed → Cancelled.
/// Transitions triggered by redelivered events are no-ops (idempotent).
/// </summary>
public sealed class RideRegistration
{
    private RideRegistration() { } // EF Core

    public Guid Id { get; private set; }
    public Guid RideId { get; private set; }
    public Guid MemberId { get; private set; }
    public string RideTitle { get; private set; } = string.Empty;
    public DateTimeOffset RideStartsAt { get; private set; }
    public RegistrationStatus Status { get; private set; }
    public string? StatusReason { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsActive => Status is RegistrationStatus.Pending or RegistrationStatus.Confirmed;

    public static RideRegistration Submit(Guid rideId, Guid memberId, string rideTitle, DateTimeOffset rideStartsAt, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        RideId = rideId,
        MemberId = memberId,
        RideTitle = rideTitle,
        RideStartsAt = rideStartsAt,
        Status = RegistrationStatus.Pending,
        SubmittedAt = now,
        UpdatedAt = now
    };

    /// <summary>Keeps the cached ride title and start time in step when the captain changes the ride.</summary>
    public void RefreshRide(string rideTitle, DateTimeOffset rideStartsAt)
    {
        if (!string.IsNullOrWhiteSpace(rideTitle)) RideTitle = rideTitle;
        RideStartsAt = rideStartsAt.ToUniversalTime();
    }

    public Result Confirm(DateTimeOffset now)
    {
        if (Status == RegistrationStatus.Confirmed) return Result.Success();
        if (Status != RegistrationStatus.Pending) return RegistrationErrors.InvalidTransition;

        Status = RegistrationStatus.Confirmed;
        StatusReason = null;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Reject(string reason, DateTimeOffset now)
    {
        if (Status == RegistrationStatus.Rejected) return Result.Success();
        if (Status != RegistrationStatus.Pending) return RegistrationErrors.InvalidTransition;

        Status = RegistrationStatus.Rejected;
        StatusReason = reason;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Cancel(string reason, DateTimeOffset now)
    {
        if (Status == RegistrationStatus.Cancelled) return Result.Success();
        if (!IsActive) return RegistrationErrors.NotCancellable;

        Status = RegistrationStatus.Cancelled;
        StatusReason = reason;
        UpdatedAt = now;
        return Result.Success();
    }
}
