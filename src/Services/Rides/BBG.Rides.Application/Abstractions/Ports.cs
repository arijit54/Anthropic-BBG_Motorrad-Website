using BBG.Rides.Domain;

namespace BBG.Rides.Application.Abstractions;

public interface IRideRepository
{
    Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken);
    void Add(Ride ride);
}

public sealed record RideSummaryDto(
    Guid Id, string Title, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, int Capacity, int SeatsAvailable);

public sealed record RideDetailsDto(
    Guid Id, string Title, string? Description, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, string? CancellationReason, int Capacity, int SeatsAvailable, Guid CaptainId);

public interface IRideReadModel
{
    Task<RideDetailsDto?> GetAsync(Guid rideId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RideSummaryDto>> ListUpcomingAsync(DateTimeOffset from, int take, CancellationToken cancellationToken);
}
