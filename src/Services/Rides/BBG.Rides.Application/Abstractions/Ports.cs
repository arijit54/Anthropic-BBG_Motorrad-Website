using BBG.Rides.Domain;

namespace BBG.Rides.Application.Abstractions;

public interface IRideRepository
{
    Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken);
    void Add(Ride ride);
}

/// <summary>The bytes of rides' posters, kept apart from the rides so lists never load them.</summary>
public interface IRidePosterStore
{
    void Add(IEnumerable<RidePoster> posters);

    /// <summary>Marks both sizes of a poster for deletion with the next save.</summary>
    Task RemoveAsync(Guid posterId, CancellationToken cancellationToken);

    Task<PosterFileDto?> GetAsync(Guid posterId, PosterVariant variant, CancellationToken cancellationToken);
}

public sealed record PosterFileDto(byte[] Data, string ContentType);

/// <summary>A ride's poster as clients see it: fetch it at /api/rides/posters/{Id}/thumb or /large.</summary>
public sealed record PosterDto(Guid Id, int Width, int Height);

/// <summary>A stop as clients send and see it. <paramref name="Kind"/> defaults to a plain waypoint.</summary>
public sealed record RouteStopDto(string Name, double Latitude, double Longitude, StopKind Kind = StopKind.Waypoint);

public sealed record RideSummaryDto(
    Guid Id, string Title, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, int Capacity, int SeatsAvailable,
    string Category, DateTimeOffset? EndsAt, bool Featured, IReadOnlyList<string> Via, int WaitlistCount, PosterDto? Poster = null);

public sealed record RideDetailsDto(
    Guid Id, string Title, string? Description, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, string? CancellationReason, int Capacity, int SeatsAvailable, Guid CaptainId,
    IReadOnlyList<RouteStopDto> Stops, int? DurationMinutes, string? RouteGeometry, string RouteSource,
    string Category, DateTimeOffset? EndsAt, bool Featured, int WaitlistCount, PosterDto? Poster = null);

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

public interface IRoadHeights
{
    /// <returns>The hills along a road line (encoded polyline), or <c>null</c> when the heights can't be read now.</returns>
    Task<UseCases.RideClimbDto?> AlongAsync(string geometry, CancellationToken cancellationToken);
}

public sealed record PlaceDto(string Name, string Address, double Latitude, double Longitude);

/// <summary>Expands a short map link (e.g. maps.app.goo.gl/…) to the full link it redirects to; null when it can't.</summary>
public interface IMapLinkResolver
{
    Task<Uri?> ExpandAsync(Uri shortLink, CancellationToken cancellationToken);
}

/// <summary>Finds places by name, and names a point on the map.</summary>
public interface IPlaceDirectory
{
    Task<IReadOnlyList<PlaceDto>> SearchAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken cancellationToken);
    Task<PlaceDto?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken);
}
