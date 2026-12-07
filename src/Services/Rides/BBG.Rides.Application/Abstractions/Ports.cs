using BBG.Rides.Domain;

namespace BBG.Rides.Application.Abstractions;

public interface IRideRepository
{
    Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken);
    void Add(Ride ride);
}

/// <summary>A stop as clients send and see it. <paramref name="Kind"/> defaults to a plain waypoint.</summary>
public sealed record RouteStopDto(string Name, double Latitude, double Longitude, StopKind Kind = StopKind.Waypoint);

public sealed record RideSummaryDto(
    Guid Id, string Title, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, int Capacity, int SeatsAvailable,
    string Category, DateTimeOffset? EndsAt, bool Featured, IReadOnlyList<string> Via, int WaitlistCount);

public sealed record RideDetailsDto(
    Guid Id, string Title, string? Description, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, string? CancellationReason, int Capacity, int SeatsAvailable, Guid CaptainId,
    IReadOnlyList<RouteStopDto> Stops, int? DurationMinutes, string? RouteGeometry, string RouteSource,
    string Category, DateTimeOffset? EndsAt, bool Featured, int WaitlistCount);

public interface IRideReadModel
{
    Task<RideDetailsDto?> GetAsync(Guid rideId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RideSummaryDto>> ListUpcomingAsync(DateTimeOffset from, int take, CancellationToken cancellationToken);
}

/// <summary>A route measured along the roads, leg by leg.</summary>
public sealed record RoadRoute(double DistanceKm, int DurationMinutes, string? Geometry, IReadOnlyList<double> LegsKm);

/// <summary>Measures a route through the stops along real roads.</summary>
public interface IRoadRouter
{
    /// <returns>The road route, or <c>null</c> when no road route could be found or the router is unavailable.</returns>
    Task<RoadRoute?> RouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken cancellationToken);
}

public sealed record PlaceDto(string Name, string Address, double Latitude, double Longitude);

/// <summary>Finds places by name, and names a point on the map.</summary>
public interface IPlaceDirectory
{
    Task<IReadOnlyList<PlaceDto>> SearchAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken cancellationToken);
    Task<PlaceDto?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken);
}
