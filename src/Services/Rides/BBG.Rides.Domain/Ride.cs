using BBG.BuildingBlocks.Common.Results;

namespace BBG.Rides.Domain;

public enum RideDifficulty
{
    Easy,
    Moderate,
    Challenging
}

public enum RideStatus
{
    Scheduled,
    Cancelled
}

public sealed record RideDetails(
    string Title,
    string? Description,
    string MeetingPoint,
    string Destination,
    DateTimeOffset StartsAt,
    int DistanceKm,
    int Capacity,
    RideDifficulty Difficulty);

/// <summary>
/// Aggregate root for a club ride. It is the single authority on seat capacity, so every
/// reservation goes through <see cref="ReserveSeat"/> and the invariants are enforced in one place.
/// </summary>
public sealed class Ride
{
    public const int MaxCapacity = 500;

    private readonly List<SeatReservation> _reservations = [];

    private Ride() { } // EF Core

    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string MeetingPoint { get; private set; } = string.Empty;
    public string Destination { get; private set; } = string.Empty;
    public DateTimeOffset StartsAt { get; private set; }
    public int DistanceKm { get; private set; }
    public int Capacity { get; private set; }
    public RideDifficulty Difficulty { get; private set; }
    public RideStatus Status { get; private set; }
    public string? CancellationReason { get; private set; }
    public Guid CaptainId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Denormalised count kept in the Ride row so that every reservation change updates the row and
    /// trips the optimistic-concurrency check; this is what prevents two consumers overbooking the last seat.
    /// </summary>
    public int ReservedSeats { get; private set; }

    public IReadOnlyCollection<SeatReservation> Reservations => _reservations.AsReadOnly();
    public int SeatsAvailable => Math.Max(0, Capacity - ReservedSeats);

    public static Result<Ride> Schedule(RideDetails details, Guid captainId, DateTimeOffset now)
    {
        var title = details.Title?.Trim() ?? string.Empty;
        var description = string.IsNullOrWhiteSpace(details.Description) ? null : details.Description.Trim();
        var meetingPoint = details.MeetingPoint?.Trim() ?? string.Empty;
        var destination = details.Destination?.Trim() ?? string.Empty;

        if (title.Length is < 3 or > 120) return RideErrors.InvalidTitle;
        if (description is { Length: > 4000 }) return RideErrors.InvalidDescription;
        if (meetingPoint.Length is 0 or > 200 || destination.Length is 0 or > 200) return RideErrors.InvalidLocation;
        if (details.StartsAt <= now) return RideErrors.StartInPast;
        if (details.Capacity is < 1 or > MaxCapacity) return RideErrors.InvalidCapacity;
        if (details.DistanceKm is < 1 or > 5000) return RideErrors.InvalidDistance;

        return new Ride
        {
            Id = Guid.NewGuid(),
            Title = title,
            Description = description,
            MeetingPoint = meetingPoint,
            Destination = destination,
            // Stored as UTC: clients send local times (e.g. +05:30), and PostgreSQL timestamptz takes UTC only.
            StartsAt = details.StartsAt.ToUniversalTime(),
            DistanceKm = details.DistanceKm,
            Capacity = details.Capacity,
            Difficulty = details.Difficulty,
            Status = RideStatus.Scheduled,
            CaptainId = captainId,
            CreatedAt = now
        };
    }

    /// <summary>
    /// Reserves a seat for a registration. Idempotent per registration id, so a redelivered
    /// message produces the same outcome instead of a second seat.
    /// </summary>
    public Result ReserveSeat(Guid registrationId, Guid memberId, DateTimeOffset now)
    {
        if (_reservations.Any(r => r.RegistrationId == registrationId)) return Result.Success();
        if (Status == RideStatus.Cancelled) return RideErrors.Cancelled;
        if (now >= StartsAt) return RideErrors.AlreadyStarted;
        if (_reservations.Any(r => r.MemberId == memberId)) return RideErrors.AlreadyRegistered;
        if (SeatsAvailable == 0) return RideErrors.Full;

        _reservations.Add(new SeatReservation(registrationId, memberId, now));
        ReservedSeats = _reservations.Count;
        return Result.Success();
    }

    /// <returns><c>true</c> when a seat was released; <c>false</c> when there was nothing to release (idempotent).</returns>
    public bool ReleaseSeat(Guid registrationId)
    {
        var released = _reservations.RemoveAll(r => r.RegistrationId == registrationId) > 0;
        ReservedSeats = _reservations.Count;
        return released;
    }

    public Result Cancel(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return RideErrors.CancellationReasonRequired;
        if (Status == RideStatus.Cancelled) return Result.Success();

        Status = RideStatus.Cancelled;
        CancellationReason = reason.Trim();
        return Result.Success();
    }
}

public sealed class SeatReservation
{
    private SeatReservation() { } // EF Core

    internal SeatReservation(Guid registrationId, Guid memberId, DateTimeOffset reservedAt)
    {
        RegistrationId = registrationId;
        MemberId = memberId;
        ReservedAt = reservedAt;
    }

    public Guid RegistrationId { get; private set; }
    public Guid MemberId { get; private set; }
    public DateTimeOffset ReservedAt { get; private set; }
}
