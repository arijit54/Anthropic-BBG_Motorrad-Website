using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Domain;

namespace BBG.Registrations.Application.Abstractions;

public interface IRegistrationRepository
{
    Task<RideRegistration?> GetAsync(Guid registrationId, CancellationToken cancellationToken);
    Task<bool> HasActiveRegistrationAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RideRegistration>> ListActiveForRideAsync(Guid rideId, CancellationToken cancellationToken);
    void Add(RideRegistration registration);
}

/// <summary>What this service needs to know about a ride. Owned by the Rides service, read over REST.</summary>
public sealed record RideSnapshot(Guid Id, string Title, DateTimeOffset StartsAt, bool IsScheduled, int SeatsAvailable);

/// <summary>Port to the Rides service (REST). Returns <c>null</c> value when the ride does not exist.</summary>
public interface IRideCatalog
{
    Task<Result<RideSnapshot?>> FindRideAsync(Guid rideId, CancellationToken cancellationToken);
}

/// <summary>Port to the Members service (REST).</summary>
public interface IMemberDirectory
{
    Task<Result<bool>> HasProfileAsync(Guid memberId, CancellationToken cancellationToken);
}

public sealed record RegistrationDto(
    Guid Id, Guid RideId, string RideTitle, DateTimeOffset RideStartsAt, string Status, string? StatusReason, DateTimeOffset SubmittedAt,
    int WaitlistPosition = 0);

public interface IRegistrationReadModel
{
    Task<RegistrationDto?> GetForMemberAsync(Guid registrationId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RegistrationDto>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> ListConfirmedMemberIdsAsync(Guid rideId, CancellationToken cancellationToken);
}
