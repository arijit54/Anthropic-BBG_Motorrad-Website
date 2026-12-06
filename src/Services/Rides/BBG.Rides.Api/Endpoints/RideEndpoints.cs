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
    public sealed record ScheduleRideRequest(
        string Title, string? Description, string MeetingPoint, string Destination,
        DateTimeOffset StartsAt, int DistanceKm, int Capacity, RideDifficulty Difficulty);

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

        rides.MapPost("/", async (ScheduleRideRequest body, ClaimsPrincipal user, ICommandHandler<ScheduleRideCommand, Guid> handler, CancellationToken ct) =>
            {
                var details = new RideDetails(body.Title, body.Description, body.MeetingPoint, body.Destination,
                    body.StartsAt, body.DistanceKm, body.Capacity, body.Difficulty);
                return (await handler.HandleAsync(new ScheduleRideCommand(details, user.GetUserId()), ct))
                    .ToHttpResult(id => Results.Created($"/api/rides/{id}", new { id }));
            })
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
}
