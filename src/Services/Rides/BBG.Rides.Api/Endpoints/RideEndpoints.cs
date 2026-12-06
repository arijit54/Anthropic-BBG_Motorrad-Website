using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using BBG.Rides.Domain;

namespace BBG.Rides.Api.Endpoints;

internal sealed class RideEndpoints : IEndpointModule
{
    /// <summary>
    /// A ride and its route. The stops run from the start to the finish; the distance is measured from them
    /// here, so clients don't send one.
    /// </summary>
    public sealed record RideRequest(
        string Title, string? Description, DateTimeOffset StartsAt, int Capacity, RideDifficulty Difficulty,
        IReadOnlyList<RouteStopDto> Stops, RideCategory Category = RideCategory.DayRide, DateTimeOffset? EndsAt = null, bool Featured = false);

    public sealed record RoutePreviewRequest(IReadOnlyList<RouteStopDto> Stops);

    public sealed record CancelRideRequest(string Reason);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var rides = app.MapGroup("/api/rides").WithTags("Rides");

        rides.MapGet("/", async (int? take, IQueryHandler<ListUpcomingRidesQuery, IReadOnlyList<RideSummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListUpcomingRidesQuery(take ?? 50), ct)).ToHttpResult(r => Results.Ok(r)))
            .AllowAnonymous();

        rides.MapGet("/{rideId:guid}", async (Guid rideId, IQueryHandler<GetRideQuery, RideDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetRideQuery(rideId), ct)).ToHttpResult(r => Results.Ok(r)))
            .AllowAnonymous();

        rides.MapPost("/", async (RideRequest body, ClaimsPrincipal user, ICommandHandler<ScheduleRideCommand, Guid> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ScheduleRideCommand(Details(body), body.Stops ?? [], user.GetUserId()), ct))
                    .ToHttpResult(id => Results.Created($"/api/rides/{id}", new { id })))
            .RequireAuthorization(Policies.Admin);

        rides.MapPut("/{rideId:guid}", async (Guid rideId, RideRequest body, ICommandHandler<UpdateRideCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new UpdateRideCommand(rideId, Details(body), body.Stops ?? []), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        // Planning helpers for the captain's route map.
        rides.MapPost("/route-preview", async (RoutePreviewRequest body, IQueryHandler<PreviewRouteQuery, RoutePlanDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new PreviewRouteQuery(body.Stops ?? []), ct)).ToHttpResult(r => Results.Ok(r)))
            .RequireAuthorization(Policies.Admin);

        rides.MapGet("/places", async (string? q, double? lat, double? lon, IQueryHandler<SearchPlacesQuery, IReadOnlyList<PlaceDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SearchPlacesQuery(q ?? string.Empty, lat, lon), ct)).ToHttpResult(r => Results.Ok(r)))
            .RequireAuthorization(Policies.Admin);

        rides.MapGet("/places/at", async (double lat, double lon, IQueryHandler<NamePlaceQuery, PlaceDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new NamePlaceQuery(lat, lon), ct)).ToHttpResult(r => Results.Ok(r)))
            .RequireAuthorization(Policies.Admin);

        rides.MapPost("/{rideId:guid}/cancel", async (Guid rideId, CancelRideRequest body, ICommandHandler<CancelRideCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new CancelRideCommand(rideId, body.Reason), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        // Service-to-service read used by the Registrations service to fail fast before queuing a request.
        app.MapGet("/internal/rides/{rideId:guid}", async (Guid rideId, IQueryHandler<GetRideQuery, RideDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetRideQuery(rideId), ct)).ToHttpResult(r => Results.Ok(r)))
            .WithTags("Internal")
            .RequireAuthorization(Policies.Service);
    }

    private static RideDetails Details(RideRequest body) =>
        new(body.Title, body.Description, body.StartsAt, body.Capacity, body.Difficulty, body.Category, body.EndsAt, body.Featured);
}
