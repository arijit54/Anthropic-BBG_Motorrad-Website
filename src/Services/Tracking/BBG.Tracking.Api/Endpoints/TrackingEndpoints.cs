using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Application.UseCases;

namespace BBG.Tracking.Api.Endpoints;

internal sealed class TrackingEndpoints : IEndpointModule
{
    public sealed record ReportPositionsRequest(IReadOnlyList<PositionReport> Positions);
    public sealed record RaiseSosRequest(double? Latitude, double? Longitude, string? Message, Guid? AlertId = null, DateTimeOffset? PressedAt = null);

    public sealed record ShareMyRideRequest(Guid RideId, PositionReport? Position, DestinationReport? Destination = null);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var rides = app.MapGroup("/api/tracking/rides/{rideId:guid}").WithTags("Live tracking").RequireAuthorization();

        // Snapshot for opening the live map, and for catching up after a reconnect.
        rides.MapGet("/", async (Guid rideId, ClaimsPrincipal user, IQueryHandler<GetLiveRideQuery, LiveRideDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetLiveRideQuery(rideId, user.ToCaller()), ct)).ToHttpResult(r => Results.Ok(r)));

        rides.MapPost("/session/start", async (Guid rideId, ClaimsPrincipal user, ICommandHandler<StartLiveSessionCommand, RideSessionDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new StartLiveSessionCommand(rideId, user.ToCaller()), ct)).ToHttpResult(r => Results.Ok(r)));

        rides.MapPost("/session/end", async (Guid rideId, ClaimsPrincipal user, ICommandHandler<EndLiveSessionCommand, RideSessionDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new EndLiveSessionCommand(rideId, user.ToCaller()), ct)).ToHttpResult(r => Results.Ok(r)));

        // One fix, or a batch a phone buffered while it had no signal.
        rides.MapPost("/positions", async (Guid rideId, ReportPositionsRequest body, ClaimsPrincipal user,
                ICommandHandler<ReportPositionsCommand, PositionsAccepted> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ReportPositionsCommand(rideId, user.ToCaller(), body.Positions ?? []), ct)).ToHttpResult(r => Results.Ok(r)));

        rides.MapPost("/positions/stop", async (Guid rideId, ClaimsPrincipal user, ICommandHandler<StopSharingCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new StopSharingCommand(rideId, user.ToCaller()), ct)).ToHttpResult(() => Results.NoContent()));

        rides.MapPost("/sos", async (Guid rideId, RaiseSosRequest body, ClaimsPrincipal user,
                ICommandHandler<RaiseSosCommand, SosAlertDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RaiseSosCommand(rideId, user.ToCaller(), body.Latitude, body.Longitude, body.Message, body.AlertId, body.PressedAt), ct))
                .ToHttpResult(r => Results.Created($"/api/tracking/sos/{r.Id}", r)));

        // Riders on rides of their own who let other signed-in riders see them (the ride log's "Start ride").
        var ridersOut = app.MapGroup("/api/tracking/riders-out").WithTags("Riders out").RequireAuthorization();

        ridersOut.MapGet("/", async (IQueryHandler<GetRidersOutQuery, IReadOnlyList<RiderOutDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetRidersOutQuery(), ct)).ToHttpResult(r => Results.Ok(r)));

        ridersOut.MapPut("/me", async (ShareMyRideRequest body, ClaimsPrincipal user, ICommandHandler<ShareMyRideCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ShareMyRideCommand(body.RideId, user.ToCaller(), body.Position, body.Destination), ct)).ToHttpResult(() => Results.NoContent()));

        ridersOut.MapDelete("/me", async (ClaimsPrincipal user, ICommandHandler<StopSharingMyRideCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new StopSharingMyRideCommand(user.ToCaller()), ct)).ToHttpResult(() => Results.NoContent()));

        var sos = app.MapGroup("/api/tracking/sos/{alertId:guid}").WithTags("SOS").RequireAuthorization();

        sos.MapPost("/acknowledge", async (Guid alertId, ClaimsPrincipal user, ICommandHandler<AcknowledgeSosCommand, SosAlertDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new AcknowledgeSosCommand(alertId, user.ToCaller()), ct)).ToHttpResult(r => Results.Ok(r)));

        sos.MapPost("/resolve", async (Guid alertId, ClaimsPrincipal user, ICommandHandler<ResolveSosCommand, SosAlertDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ResolveSosCommand(alertId, user.ToCaller()), ct)).ToHttpResult(r => Results.Ok(r)));
    }
}
