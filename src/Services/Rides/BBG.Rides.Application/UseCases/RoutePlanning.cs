using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

/// <summary>A route as the captain sees it while planning: total, per leg, and the line to draw.</summary>
public sealed record RoutePlanDto(
    IReadOnlyList<RouteStopDto> Stops, double DistanceKm, int? DurationMinutes, string? Geometry,
    IReadOnlyList<double> LegsKm, string Source);

/// <summary>
/// Turns the stops a captain picked into a measured <see cref="RideRoute"/>: along the roads when the router
/// answers, otherwise as straight lines between the stops, so planning a ride never depends on the router.
/// </summary>
public interface IRoutePlanning
{
    Task<Result<(RideRoute Route, IReadOnlyList<double> LegsKm)>> PlanAsync(IReadOnlyList<RouteStopDto> stops, CancellationToken cancellationToken);
}

internal sealed class RoutePlanning(IRoadRouter router) : IRoutePlanning
{
    public async Task<Result<(RideRoute Route, IReadOnlyList<double> LegsKm)>> PlanAsync(
        IReadOnlyList<RouteStopDto> stops, CancellationToken cancellationToken)
    {
        if (stops is null || stops.Count is < RideRoute.MinStops or > RideRoute.MaxStops) return RideErrors.InvalidStopCount;

        var routeStops = new List<RouteStop>(stops.Count);
        foreach (var s in stops)
        {
            var stop = RouteStop.Create(s.Name, s.Latitude, s.Longitude, s.Kind);
            if (stop.IsFailure) return stop.Error;
            routeStops.Add(stop.Value);
        }

        var road = await router.RouteAsync(routeStops, cancellationToken);
        if (road is not null)
            return (new RideRoute(routeStops, road.DistanceKm, road.DurationMinutes, road.Geometry, RouteSource.Road), road.LegsKm);

        var legs = Enumerable.Range(1, routeStops.Count - 1)
            .Select(i => GeoMath.HaversineKm(routeStops[i - 1].Latitude, routeStops[i - 1].Longitude, routeStops[i].Latitude, routeStops[i].Longitude))
            .ToList();
        return (new RideRoute(routeStops, legs.Sum(), null, null, RouteSource.StraightLine), legs);
    }
}

public sealed record PreviewRouteQuery(IReadOnlyList<RouteStopDto> Stops) : IQuery<RoutePlanDto>;

internal sealed class PreviewRouteHandler(IRoutePlanning planning) : IQueryHandler<PreviewRouteQuery, RoutePlanDto>
{
    public async Task<Result<RoutePlanDto>> HandleAsync(PreviewRouteQuery query, CancellationToken cancellationToken)
    {
        var planned = await planning.PlanAsync(query.Stops, cancellationToken);
        if (planned.IsFailure) return planned.Error;

        var (route, legs) = planned.Value;
        return new RoutePlanDto(
            route.Stops.Select(s => new RouteStopDto(s.Name, s.Latitude, s.Longitude, s.Kind)).ToList(),
            Math.Round(route.DistanceKm, 1), route.DurationMinutes, route.Geometry,
            legs.Select(l => Math.Round(l, 1)).ToList(), route.Source.ToString());
    }
}

public sealed record SearchPlacesQuery(string Text, double? NearLatitude, double? NearLongitude) : IQuery<IReadOnlyList<PlaceDto>>;

/// <summary>
/// The planner's search box: a place name, coordinates, or a Google Maps link (full or short). Coordinates and links
/// give exactly one place, so a captain can add any spot Google knows even when the open map data lacks it.
/// </summary>
internal sealed class SearchPlacesHandler(IPlaceDirectory places, IMapLinkResolver links) : IQueryHandler<SearchPlacesQuery, IReadOnlyList<PlaceDto>>
{
    private const int MaxNameLength = 200, MaxLinkLength = 2000;

    public async Task<Result<IReadOnlyList<PlaceDto>>> HandleAsync(SearchPlacesQuery query, CancellationToken cancellationToken)
    {
        var text = query.Text?.Trim() ?? string.Empty;
        if (text.Length is < 3 or > MaxLinkLength) return Found([]);

        if (MapLinks.TryCoordinates(text, out var lat, out var lon))
            return Found(await PinAsync(lat, lon, null, null, cancellationToken) is { } at ? [at] : []);

        if (MapLinks.TryLink(text, out var link))
        {
            if (MapLinks.IsShortLink(link) && await links.ExpandAsync(link, cancellationToken) is { } expanded) link = expanded;
            if (MapLinks.Parse(link) is not { } pin) return Found([]);
            if (pin.HasPosition)
                return Found(await PinAsync(pin.Latitude!.Value, pin.Longitude!.Value, pin.Name, pin.Address, cancellationToken) is { } p ? [p] : []);
            // A link with a name but no position (Google's app often shares "?q=Name, Address"): search for the name,
            // then for the whole of it.
            var byName = await places.SearchAsync(Trim(pin.Name!, MaxNameLength), query.NearLatitude, query.NearLongitude, cancellationToken);
            if (byName.Count > 0 || pin.Address is null) return Found(byName);
            return Found(await places.SearchAsync(Trim(pin.Address, MaxNameLength), query.NearLatitude, query.NearLongitude, cancellationToken));
        }

        if (text.Length > MaxNameLength) return Found([]);
        return Found(await places.SearchAsync(text, query.NearLatitude, query.NearLongitude, cancellationToken));
    }

    private async Task<PlaceDto?> PinAsync(double lat, double lon, string? name, string? address, CancellationToken cancellationToken)
    {
        if (RouteStop.Create("x", lat, lon).IsFailure) return null;
        if (!string.IsNullOrWhiteSpace(name))
            return new PlaceDto(Trim(name, 120), Trim(address ?? string.Empty, 300), lat, lon);
        return await places.ReverseAsync(lat, lon, cancellationToken)
               ?? new PlaceDto(FormattableString.Invariant($"{lat:0.0000}, {lon:0.0000}"), string.Empty, lat, lon);
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static Result<IReadOnlyList<PlaceDto>> Found(IReadOnlyList<PlaceDto> places) => Result<IReadOnlyList<PlaceDto>>.Success(places);
}

public sealed record NamePlaceQuery(double Latitude, double Longitude) : IQuery<PlaceDto>;

internal sealed class NamePlaceHandler(IPlaceDirectory places) : IQueryHandler<NamePlaceQuery, PlaceDto>
{
    public async Task<Result<PlaceDto>> HandleAsync(NamePlaceQuery query, CancellationToken cancellationToken)
    {
        if (RouteStop.Create("x", query.Latitude, query.Longitude).IsFailure) return RideErrors.InvalidStopPosition;

        // Without a name from the directory, the coordinates themselves are a usable stop name.
        return await places.ReverseAsync(query.Latitude, query.Longitude, cancellationToken)
               ?? new PlaceDto(FormattableString.Invariant($"{query.Latitude:0.0000}, {query.Longitude:0.0000}"), string.Empty,
                   query.Latitude, query.Longitude);
    }
}
