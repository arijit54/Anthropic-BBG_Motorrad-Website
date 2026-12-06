using BBG.BuildingBlocks.Common.Results;

namespace BBG.Registrations.Domain;

public enum RegistrationStatus
{
    /// <summary>Accepted by this service; waiting for the Rides service to reserve a seat.</summary>
    Pending,
    Confirmed,

    /// <summary>The ride was full: the rider waits in line and is confirmed when a seat frees up.</summary>
    Waitlisted,
    Rejected,
    Cancelled
}

/// <summary>
/// State machine for one member's request to join one ride:
/// Pending → Confirmed | Waitlisted | Rejected; Waitlisted → Confirmed; Pending/Waitlisted/Confirmed → Cancelled.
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

    public bool IsActive => Status is RegistrationStatus.Pending or RegistrationStatus.Waitlisted or RegistrationStatus.Confirmed;

    /// <summary>The place in line when the rider joined the waitlist (1 = next); 0 otherwise.</summary>
    public int WaitlistPosition { get; private set; }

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
        if (Status is not (RegistrationStatus.Pending or RegistrationStatus.Waitlisted)) return RegistrationErrors.InvalidTransition;

        Status = RegistrationStatus.Confirmed;
        StatusReason = null;
        WaitlistPosition = 0;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>The ride is full; the Rides service queued the rider at <paramref name="position"/>.</summary>
    public Result Waitlist(int position, DateTimeOffset now)
    {
        if (Status == RegistrationStatus.Waitlisted) return Result.Success();
        if (Status != RegistrationStatus.Pending) return RegistrationErrors.InvalidTransition;

        Status = RegistrationStatus.Waitlisted;
        WaitlistPosition = Math.Max(1, position);
        StatusReason = $"Ride full: joined the waitlist at #{WaitlistPosition}";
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
        WaitlistPosition = 0;
        UpdatedAt = now;
        return Result.Success();
    }
}
