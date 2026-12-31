using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Domain;

namespace BBG.Registrations.Application.Abstractions;

public interface IRegistrationRepository
{
    Task<RideRegistration?> GetAsync(Guid registrationId, CancellationToken cancellationToken);
    Task<bool> HasActiveRegistrationAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RideRegistration>> ListActiveForRideAsync(Guid rideId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RideRegistration>> ListActiveForMemberAsync(Guid memberId, CancellationToken cancellationToken);
    void Add(RideRegistration registration);
}

/// <summary>What this service needs to know about a ride. Owned by the Rides service, read over REST.</summary>
public sealed record RideSnapshot(Guid Id, string Title, DateTimeOffset StartsAt, bool IsScheduled, int SeatsAvailable, Guid CaptainId = default);

/// <summary>Port to the Rides service (REST). Returns <c>null</c> value when the ride does not exist.</summary>
public interface IRideCatalog
{
    Task<Result<RideSnapshot?>> FindRideAsync(Guid rideId, CancellationToken cancellationToken);
}

/// <summary>Port to the Members service (REST).</summary>
public interface IMemberDirectory
{
    Task<Result<bool>> HasProfileAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Names, cities, handles and phone numbers of several riders at once; unknown ids are left out.</summary>
    Task<Result<IReadOnlyList<RiderContact>>> GetRidersAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);
}

/// <summary>A rider as the Members service describes them.</summary>
public sealed record RiderContact(Guid Id, string FullName, string? City, string Handle, string PhoneNumber, bool OnLeaderboard = false);

/// <summary>One active registration on a ride's list.</summary>
public sealed record RosterEntry(Guid MemberId, RegistrationStatus Status, int WaitlistPosition, DateTimeOffset SubmittedAt);

/// <summary>
/// A rider on a ride's list. <see cref="PhoneNumber"/> is given to the ride's captains only; riders see each other's
/// names, cities and rider pages.
/// </summary>
public sealed record RosterRiderDto(
    Guid MemberId, string FullName, string? City, string? Handle, string Status, int WaitlistPosition, DateTimeOffset RegisteredAt,
    string? PhoneNumber, bool IsYou);

/// <summary>
/// Who's riding. Captains get every active registration (confirmed, pending, waitlisted) with phone numbers; a registered
/// rider gets the confirmed riders and how many wait for a seat.
/// </summary>
public sealed record RideRosterDto(bool AsCaptain, IReadOnlyList<RosterRiderDto> Riders, int WaitlistCount, int PendingCount);

public sealed record RegistrationDto(
    Guid Id, Guid RideId, string RideTitle, DateTimeOffset RideStartsAt, string Status, string? StatusReason, DateTimeOffset SubmittedAt,
    int WaitlistPosition = 0);

/// <summary>How many club rides a rider took part in.</summary>
public sealed record RidesJoined(Guid MemberId, int Count);

/// <summary>One rider on the leaderboard, best first; the same shape as the Members service's. Only riders who chose to be on it.</summary>
public sealed record LeaderboardRowDto(string Handle, string FullName, decimal Value, bool Me);

public interface IRegistrationReadModel
{
    /// <summary>Confirmed seats on rides that started between two moments, by rider.</summary>
    Task<IReadOnlyList<RidesJoined>> CountRidesJoinedAsync(DateTimeOffset? from, DateTimeOffset until, CancellationToken cancellationToken);
    Task<RegistrationDto?> GetForMemberAsync(Guid registrationId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RegistrationDto>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> ListConfirmedMemberIdsAsync(Guid rideId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RosterEntry>> ListActiveForRideAsync(Guid rideId, CancellationToken cancellationToken);
}
