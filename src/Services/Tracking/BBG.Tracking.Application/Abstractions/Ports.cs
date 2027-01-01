using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application.Abstractions;

/// <summary>The signed-in caller, as the API layer read them from the access token.</summary>
public sealed record Caller(Guid Id, string Name, bool IsAdmin);

/// <summary>
/// Who may take part in a ride's live data. Owned by the Rides service (ride, leader) and the
/// Registrations service (confirmed riders); read over REST.
/// </summary>
public sealed record RideRoster(Guid RideId, string Title, DateTimeOffset StartsAt, bool IsScheduled, Guid LeaderId, IReadOnlySet<Guid> ConfirmedRiderIds)
{
    public bool IsLeader(Caller caller) => caller.IsAdmin || caller.Id == LeaderId;
    public bool IsParticipant(Caller caller) => IsLeader(caller) || ConfirmedRiderIds.Contains(caller.Id);

    /// <summary>Everyone who should hear about an emergency on this ride, except the rider in trouble.</summary>
    public IReadOnlyList<Guid> EveryoneExcept(Guid memberId) =>
        ConfirmedRiderIds.Append(LeaderId).Where(id => id != memberId).Distinct().ToList();
}

/// <summary>Port to the Rides and Registrations services. A null value means the ride does not exist.</summary>
public interface IRideRosterProvider
{
    Task<Result<RideRoster?>> GetAsync(Guid rideId, CancellationToken cancellationToken);
}

public interface IRideSessionRepository
{
    Task<RideSession?> GetAsync(Guid rideId, CancellationToken cancellationToken);
    void Add(RideSession session);
}

public interface IRiderPositionRepository
{
    Task<RiderPosition?> GetAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RiderPosition>> ListForRideAsync(Guid rideId, CancellationToken cancellationToken);
    /// <summary>Riders on live rides who are sharing but were last heard from in this window, and whose leader does not know yet.</summary>
    Task<IReadOnlyList<RiderPosition>> ListSilentOnLiveRidesAsync(DateTimeOffset heardAfter, DateTimeOffset heardBefore, CancellationToken cancellationToken);
    void Add(RiderPosition position);
    Task DeleteForRideAsync(Guid rideId, CancellationToken cancellationToken);
}

/// <summary>Riders on rides of their own who let others see them. Independent of club rides.</summary>
public interface IRiderOutRepository
{
    Task<RiderOut?> GetAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RiderOut>> ListHeardSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);
    void Add(RiderOut rider);
    Task DeleteAsync(Guid memberId, CancellationToken cancellationToken);
    Task DeleteSilentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);
}

public interface ISosAlertRepository
{
    Task<SosAlert?> GetAsync(Guid alertId, CancellationToken cancellationToken);
    Task<SosAlert?> FindUnresolvedAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SosAlert>> ListUnresolvedForRideAsync(Guid rideId, CancellationToken cancellationToken);
    void Add(SosAlert alert);
}

public sealed record RideSessionDto(Guid RideId, string Status, Guid StartedBy, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);

public sealed record RiderPositionDto(
    Guid MemberId, string DisplayName, bool IsLeader, double Latitude, double Longitude,
    double? SpeedKmh, double? HeadingDegrees, double? AccuracyMetres, DateTimeOffset RecordedAt, bool SharingStopped = false);

public sealed record SosAlertDto(
    Guid Id, Guid RideId, Guid MemberId, string MemberName, double? Latitude, double? Longitude, string? Message,
    string Status, DateTimeOffset RaisedAt, DateTimeOffset UpdatedAt, string? AcknowledgedByName, string? ResolvedByName,
    DateTimeOffset? PressedAt = null);

public sealed record LiveRideDto(
    Guid RideId, string Title, Guid LeaderId, bool IsLeader, RideSessionDto? Session,
    IReadOnlyList<RiderPositionDto> Riders, IReadOnlyList<SosAlertDto> OpenAlerts);

/// <summary>
/// Pushes changes to everyone watching a ride (implemented with SignalR in the API layer).
/// Delivery is best effort: the REST snapshot is the source of truth for a client that reconnects.
/// </summary>
public interface ILiveRideFeed
{
    Task SessionChangedAsync(RideSessionDto session, CancellationToken cancellationToken);
    Task PositionsChangedAsync(Guid rideId, IReadOnlyList<RiderPositionDto> positions, CancellationToken cancellationToken);
    Task SosChangedAsync(SosAlertDto alert, CancellationToken cancellationToken);
}

/// <summary>Deletes everything this service stores about one member. Safe to repeat.</summary>
public interface IMemberDataEraser
{
    Task EraseAsync(Guid memberId, CancellationToken cancellationToken);
}
