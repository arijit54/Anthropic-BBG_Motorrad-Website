using BBG.BuildingBlocks.Common.Results;

namespace BBG.Rides.Domain;

public enum RideDifficulty
{
    Easy,
    Moderate,
    Challenging
}

/// <summary>What an update changed, so riders are told only about what matters to them.</summary>
[Flags]
public enum RideChanges
{
    None = 0,
    Title = 1,
    Description = 2,
    StartTime = 4,
    Capacity = 8,
    Difficulty = 16,
    Route = 32,
    Category = 64
}

public enum RideStatus
{
    Scheduled,
    Cancelled
}

/// <summary>The kind of ride, which riders filter by.</summary>
public enum RideCategory
{
    /// <summary>Out and back the same day.</summary>
    DayRide,

    /// <summary>Two or three days, usually over a weekend.</summary>
    Weekend,

    /// <summary>A multi-day expedition.</summary>
    Expedition
}

/// <summary>
/// What a captain decides about a ride apart from its route. <see cref="EndsAt"/> is when riders are back
/// (required for weekend rides and expeditions); <see cref="Featured"/> puts the ride in the spotlight.
/// </summary>
public sealed record RideDetails(
    string Title,
    string? Description,
    DateTimeOffset StartsAt,
    int Capacity,
    RideDifficulty Difficulty,
    RideCategory Category = RideCategory.DayRide,
    DateTimeOffset? EndsAt = null,
    bool Featured = false);

/// <summary>
/// Aggregate root for a club ride. It is the single authority on seat capacity, so every
/// reservation goes through <see cref="ReserveSeat"/> and the invariants are enforced in one place.
/// </summary>
public sealed class Ride
{
    public const int MaxCapacity = 500;
    public const int MaxDays = 60;

    /// <summary>How many riders may queue for a full ride.</summary>
    public const int MaxWaitlist = 100;

    private readonly List<SeatReservation> _reservations = [];
    private readonly List<WaitlistEntry> _waitlist = [];
    private readonly List<RouteStop> _stops = [];

    private Ride() { } // EF Core

    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string MeetingPoint { get; private set; } = string.Empty;
    public string Destination { get; private set; } = string.Empty;
    public DateTimeOffset StartsAt { get; private set; }
    public int DistanceKm { get; private set; }
    public int? DurationMinutes { get; private set; }
    public RouteSource RouteSource { get; private set; }

    /// <summary>The road line through the stops as an encoded polyline; null when it is drawn as straight lines.</summary>
    public string? RouteGeometry { get; private set; }
    public int Capacity { get; private set; }
    public RideDifficulty Difficulty { get; private set; }
    public RideCategory Category { get; private set; }

    /// <summary>When riders are back; null for a day ride planned without one.</summary>
    public DateTimeOffset? EndsAt { get; private set; }

    public bool IsFeatured { get; private set; }

    /// <summary>The ride's poster, if the captain made one; its bytes are kept apart, in <see cref="RidePoster"/>.</summary>
    public Guid? PosterId { get; private set; }
    public int PosterWidth { get; private set; }
    public int PosterHeight { get; private set; }
    public RideStatus Status { get; private set; }
    public string? CancellationReason { get; private set; }
    public Guid CaptainId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Denormalised count kept in the Ride row so that every reservation change updates the row and
    /// trips the optimistic-concurrency check; this is what prevents two consumers overbooking the last seat.
    /// </summary>
    public int ReservedSeats { get; private set; }

    /// <summary>Denormalised like <see cref="ReservedSeats"/>, so a waitlist change also trips the concurrency check.</summary>
    public int WaitlistCount { get; private set; }

    public IReadOnlyCollection<SeatReservation> Reservations => _reservations.AsReadOnly();

    /// <summary>Riders waiting for a seat, first come first served.</summary>
    public IReadOnlyList<WaitlistEntry> Waitlist =>
        _waitlist.OrderBy(w => w.JoinedAt).ThenBy(w => w.RegistrationId).ToList().AsReadOnly();

    /// <summary>Everyone the ride concerns: riders holding seats and riders waiting for one.</summary>
    public IReadOnlyList<Guid> RiderIds => _reservations.Select(r => r.MemberId).Concat(_waitlist.Select(w => w.MemberId)).ToList();

    /// <summary>Start, stops along the way and finish, in riding order. Empty for rides planned before routes existed.</summary>
    public IReadOnlyList<RouteStop> Stops => _stops.AsReadOnly();
    public int SeatsAvailable => Math.Max(0, Capacity - ReservedSeats);

    public static Result<Ride> Schedule(RideDetails details, RideRoute route, Guid captainId, DateTimeOffset now)
    {
        var validation = Validate(details, route, now);
        if (validation.IsFailure) return validation.Error;

        var ride = new Ride
        {
            Id = Guid.NewGuid(),
            Status = RideStatus.Scheduled,
            CaptainId = captainId,
            CreatedAt = now
        };
        ride.Apply(details, route);
        return ride;
    }

    /// <summary>
    /// Changes a ride that hasn't started yet. Seats already taken stay taken, so the capacity can't drop below them.
    /// </summary>
    public Result<RideChanges> Update(RideDetails details, RideRoute route, DateTimeOffset now)
    {
        if (Status == RideStatus.Cancelled) return RideErrors.Cancelled;
        if (now >= StartsAt) return RideErrors.AlreadyStarted;

        var validation = Validate(details, route, now);
        if (validation.IsFailure) return validation.Error;
        if (details.Capacity < ReservedSeats) return RideErrors.CapacityBelowReserved(ReservedSeats);

        var before = (Title, Description, StartsAt, EndsAt, Capacity, Difficulty, Category, IsFeatured, Route: RouteKey());
        Apply(details, route);

        var changes = RideChanges.None;
        if (Title != before.Title) changes |= RideChanges.Title;
        if (Description != before.Description) changes |= RideChanges.Description;
        if (StartsAt != before.StartsAt || EndsAt != before.EndsAt) changes |= RideChanges.StartTime;
        if (Category != before.Category || IsFeatured != before.IsFeatured) changes |= RideChanges.Category;
        if (Capacity != before.Capacity) changes |= RideChanges.Capacity;
        if (Difficulty != before.Difficulty) changes |= RideChanges.Difficulty;
        if (RouteKey() != before.Route) changes |= RideChanges.Route;
        return changes;
    }

    private string RouteKey() =>
        string.Join('|', _stops.Select(s => FormattableString.Invariant($"{s.Name}:{s.Kind}@{s.Latitude},{s.Longitude}"))) + "#" + DistanceKm;

    private static Result Validate(RideDetails details, RideRoute route, DateTimeOffset now)
    {
        var title = details.Title?.Trim() ?? string.Empty;
        if (title.Length is < 3 or > 120) return RideErrors.InvalidTitle;
        if (details.Description?.Trim() is { Length: > 4000 }) return RideErrors.InvalidDescription;
        if (details.StartsAt <= now) return RideErrors.StartInPast;
        if (details.Capacity is < 1 or > MaxCapacity) return RideErrors.InvalidCapacity;
        if (!Enum.IsDefined(details.Category)) return RideErrors.InvalidCategory;
        if (details.EndsAt is { } end && (end < details.StartsAt || end - details.StartsAt > TimeSpan.FromDays(MaxDays))) return RideErrors.InvalidEnd;
        if (details.Category != RideCategory.DayRide && details.EndsAt is null) return RideErrors.EndRequired;

        if (route.Stops is null || route.Stops.Count is < RideRoute.MinStops or > RideRoute.MaxStops) return RideErrors.InvalidStopCount;
        if (route.Geometry is { Length: > RideRoute.MaxGeometryLength }) return RideErrors.InvalidRoute;
        if (route.DurationMinutes is < 0) return RideErrors.InvalidRoute;
        if (!double.IsFinite(route.DistanceKm) || RoundKm(route.DistanceKm) is < 1 or > 5000) return RideErrors.InvalidDistance;
        return Result.Success();
    }

    private void Apply(RideDetails details, RideRoute route)
    {
        Title = details.Title.Trim();
        Description = string.IsNullOrWhiteSpace(details.Description) ? null : details.Description.Trim();
        // Stored as UTC: clients send local times (e.g. +05:30), and PostgreSQL timestamptz takes UTC only.
        StartsAt = details.StartsAt.ToUniversalTime();
        Capacity = details.Capacity;
        Difficulty = details.Difficulty;
        Category = details.Category;
        EndsAt = details.EndsAt?.ToUniversalTime();
        IsFeatured = details.Featured;

        _stops.Clear();
        _stops.AddRange(route.Stops);
        MeetingPoint = route.Stops[0].Name;
        Destination = route.Stops[^1].Name;
        DistanceKm = RoundKm(route.DistanceKm);
        DurationMinutes = route.DurationMinutes;
        RouteGeometry = route.Geometry;
        RouteSource = route.Source;
    }

    private static int RoundKm(double km) => (int)Math.Round(km, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Reserves a seat for a registration, or puts the rider on the waitlist when the ride is full.
    /// Idempotent per registration id, so a redelivered message produces the same outcome instead of a second seat.
    /// </summary>
    public Result<SeatOutcome> ReserveSeat(Guid registrationId, Guid memberId, DateTimeOffset now)
    {
        if (_reservations.Any(r => r.RegistrationId == registrationId)) return SeatOutcome.Reserved;
        if (_waitlist.Any(w => w.RegistrationId == registrationId)) return SeatOutcome.Waitlisted(PositionOf(registrationId));
        if (Status == RideStatus.Cancelled) return RideErrors.Cancelled;
        if (now >= StartsAt) return RideErrors.AlreadyStarted;
        if (_reservations.Any(r => r.MemberId == memberId) || _waitlist.Any(w => w.MemberId == memberId)) return RideErrors.AlreadyRegistered;

        if (SeatsAvailable == 0)
        {
            if (_waitlist.Count >= MaxWaitlist) return RideErrors.WaitlistFull;
            _waitlist.Add(new WaitlistEntry(registrationId, memberId, now));
            WaitlistCount = _waitlist.Count;
            return SeatOutcome.Waitlisted(PositionOf(registrationId));
        }

        _reservations.Add(new SeatReservation(registrationId, memberId, now));
        ReservedSeats = _reservations.Count;
        return SeatOutcome.Reserved;
    }

    /// <summary>1 for the next rider in line.</summary>
    public int PositionOf(Guid registrationId)
    {
        var index = Waitlist.Select(w => w.RegistrationId).ToList().IndexOf(registrationId);
        return index < 0 ? 0 : index + 1;
    }

    /// <summary>Frees a seat, or a place on the waitlist.</summary>
    /// <returns><c>true</c> when something was released; <c>false</c> when there was nothing to release (idempotent).</returns>
    public bool ReleaseSeat(Guid registrationId)
    {
        var released = _reservations.RemoveAll(r => r.RegistrationId == registrationId) > 0
                       | _waitlist.RemoveAll(w => w.RegistrationId == registrationId) > 0;
        ReservedSeats = _reservations.Count;
        WaitlistCount = _waitlist.Count;
        return released;
    }

    /// <summary>
    /// Gives free seats to the riders at the front of the waitlist. Nothing moves once the ride has started or
    /// been cancelled.
    /// </summary>
    /// <returns>The riders who now hold a seat, in the order they joined.</returns>
    public IReadOnlyList<WaitlistEntry> PromoteWaitlisted(DateTimeOffset now)
    {
        if (Status == RideStatus.Cancelled || now >= StartsAt || _waitlist.Count == 0 || SeatsAvailable == 0) return [];

        var promoted = Waitlist.Take(SeatsAvailable).ToList();
        foreach (var entry in promoted)
        {
            _waitlist.Remove(entry);
            _reservations.Add(new SeatReservation(entry.RegistrationId, entry.MemberId, now));
        }

        ReservedSeats = _reservations.Count;
        WaitlistCount = _waitlist.Count;
        return promoted;
    }

    /// <summary>Gives the ride a poster. Returns the id of the poster it replaces, if any, so its bytes can be deleted.</summary>
    public Result<Guid?> SetPoster(Guid posterId, int width, int height)
    {
        if (Status == RideStatus.Cancelled) return RideErrors.Cancelled;
        if (width is < 1 or > RidePoster.MaxEdge || height is < 1 or > RidePoster.MaxEdge) return RideErrors.InvalidPosterSize;

        var previous = PosterId;
        (PosterId, PosterWidth, PosterHeight) = (posterId, width, height);
        return previous;
    }

    /// <summary>Takes the poster away. Returns the id of the poster removed, if there was one.</summary>
    public Guid? RemovePoster()
    {
        var previous = PosterId;
        (PosterId, PosterWidth, PosterHeight) = (null, 0, 0);
        return previous;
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

/// <summary>What happened to a request for a seat: a seat, or a place in the queue for one.</summary>
public sealed record SeatOutcome(bool OnWaitlist, int Position)
{
    public static readonly SeatOutcome Reserved = new(false, 0);
    public static SeatOutcome Waitlisted(int position) => new(true, position);
}

public sealed class WaitlistEntry
{
    private WaitlistEntry() { } // EF Core

    internal WaitlistEntry(Guid registrationId, Guid memberId, DateTimeOffset joinedAt)
    {
        RegistrationId = registrationId;
        MemberId = memberId;
        JoinedAt = joinedAt;
    }

    public Guid RegistrationId { get; private set; }
    public Guid MemberId { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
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
