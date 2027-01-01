using System.Globalization;
using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using BBG.Rides.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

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

    /// <summary>Both sizes plus the form fields: well under this once the browser has prepared them.</summary>
    private const long MaxPosterUploadBytes = RidePoster.MaxLargeBytes + RidePoster.MaxThumbBytes + 16 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var rides = app.MapGroup("/api/rides").WithTags("Rides");

        rides.MapGet("/", async (int? take, IQueryHandler<ListUpcomingRidesQuery, IReadOnlyList<RideSummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListUpcomingRidesQuery(take ?? 50), ct)).ToHttpResult(r => Results.Ok(r)))
            .AllowAnonymous();

        rides.MapGet("/{rideId:guid}", async (Guid rideId, IQueryHandler<GetRideQuery, RideDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetRideQuery(rideId), ct)).ToHttpResult(r => Results.Ok(r)))
            .AllowAnonymous();

        rides.MapGet("/{rideId:guid}/climb", async (Guid rideId, IQueryHandler<GetRideClimbQuery, RideClimbDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetRideClimbQuery(rideId), ct)).ToHttpResult(r => Results.Ok(r)))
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

        // Finding a place is for every rider: also to choose where a ride of their own goes.
        rides.MapGet("/places", async (string? q, double? lat, double? lon, IQueryHandler<SearchPlacesQuery, IReadOnlyList<PlaceDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SearchPlacesQuery(q ?? string.Empty, lat, lon), ct)).ToHttpResult(r => Results.Ok(r)))
            .RequireAuthorization();

        rides.MapGet("/places/at", async (double lat, double lon, IQueryHandler<NamePlaceQuery, PlaceDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new NamePlaceQuery(lat, lon), ct)).ToHttpResult(r => Results.Ok(r)))
            .RequireAuthorization();

        // The road from here to one place, for a rider's own ride.
        rides.MapGet("/way", async (double fromLat, double fromLon, double toLat, double toLon, IQueryHandler<PreviewRouteQuery, RoutePlanDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new PreviewRouteQuery([new RouteStopDto("Start", fromLat, fromLon), new RouteStopDto("Destination", toLat, toLon)]), ct)).ToHttpResult(r => Results.Ok(r)))
            .RequireAuthorization();

        rides.MapPost("/{rideId:guid}/cancel", async (Guid rideId, CancelRideRequest body, ICommandHandler<CancelRideCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new CancelRideCommand(rideId, body.Reason), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        // Service-to-service read used by the Registrations service to fail fast before queuing a request.
        // multipart/form-data: width, height, thumb, large. Read by hand, so no antiforgery binding applies:
        // the API is called with a bearer token, never with cookies.
        rides.MapPut("/{rideId:guid}/poster", async (Guid rideId, HttpRequest request, ICommandHandler<SetRidePosterCommand, PosterDto> handler, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return Results.Problem(statusCode: 415, title: "rides.form_expected", detail: "Send the poster as multipart/form-data.");
                var form = await request.ReadFormAsync(ct);
                var command = new SetRidePosterCommand(rideId, Int(form["width"]), Int(form["height"]),
                    await ReadAsync(form.Files["thumb"], ct), await ReadAsync(form.Files["large"], ct));
                return (await handler.HandleAsync(command, ct)).ToHttpResult(p => Results.Ok(p));
            })
            .RequireAuthorization(Policies.Admin)
            .WithMetadata(new RequestSizeLimitAttribute(MaxPosterUploadBytes));

        rides.MapDelete("/{rideId:guid}/poster", async (Guid rideId, ICommandHandler<RemoveRidePosterCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RemoveRidePosterCommand(rideId), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        // The poster itself, for <img src>. A new poster gets a new id, so the bytes behind an address never change.
        rides.MapGet("/posters/{posterId:guid}/{variant}", async (Guid posterId, string variant, HttpContext http,
                IQueryHandler<GetRidePosterQuery, PosterFileDto> handler, CancellationToken ct) =>
            {
                if (!Enum.TryParse<PosterVariant>(variant, ignoreCase: true, out var size) || !Enum.IsDefined(size)) return Results.NotFound();
                var result = await handler.HandleAsync(new GetRidePosterQuery(posterId, size), ct);
                if (result.IsFailure) return result.Error.ToProblem();

                http.Response.Headers[HeaderNames.CacheControl] = "public, max-age=31536000, immutable";
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                return Results.File(result.Value.Data, result.Value.ContentType);
            })
            .AllowAnonymous();

        app.MapGet("/internal/rides/{rideId:guid}", async (Guid rideId, IQueryHandler<GetRideQuery, RideDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetRideQuery(rideId), ct)).ToHttpResult(r => Results.Ok(r)))
            .WithTags("Internal")
            .RequireAuthorization(Policies.Service);
    }

    private static RideDetails Details(RideRequest body) =>
        new(body.Title, body.Description, body.StartsAt, body.Capacity, body.Difficulty, body.Category, body.EndsAt, body.Featured);

    private static int Int(string? value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<ImageFile> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0 || file.Length > RidePoster.MaxLargeBytes) return new ImageFile([], file?.ContentType ?? string.Empty);
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return new ImageFile(buffer.ToArray(), file.ContentType);
    }
}
