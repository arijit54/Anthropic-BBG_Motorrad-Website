using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Application.UseCases;

namespace BBG.Registrations.Api.Endpoints;

internal sealed class RegistrationEndpoints : IEndpointModule
{
    public sealed record SubmitRegistrationRequest(Guid RideId);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/registrations").WithTags("Ride registrations").RequireAuthorization();

        // 202 Accepted: the seat is confirmed asynchronously; poll GET /{id} or watch notifications.
        group.MapPost("/", async (SubmitRegistrationRequest body, ClaimsPrincipal user,
                ICommandHandler<SubmitRegistrationCommand, RegistrationDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new SubmitRegistrationCommand(body.RideId, user.GetUserId()), ct))
                .ToHttpResult(r => Results.Accepted($"/api/registrations/{r.Id}", r)));

        group.MapGet("/me", async (ClaimsPrincipal user, IQueryHandler<ListMyRegistrationsQuery, IReadOnlyList<RegistrationDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListMyRegistrationsQuery(user.GetUserId()), ct)).ToHttpResult(r => Results.Ok(r)));

        group.MapGet("/{registrationId:guid}", async (Guid registrationId, ClaimsPrincipal user,
                IQueryHandler<GetMyRegistrationQuery, RegistrationDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetMyRegistrationQuery(registrationId, user.GetUserId()), ct)).ToHttpResult(r => Results.Ok(r)));

        // Club rides joined, for the leaderboard. The other columns are the Members service's.
        group.MapGet("/leaderboard", async (string? period, ClaimsPrincipal user,
                IQueryHandler<GetClubRidesLeaderboardQuery, IReadOnlyList<LeaderboardRowDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetClubRidesLeaderboardQuery(user.GetUserId(), period), ct)).ToHttpResult(r => Results.Ok(r)));

        // Who's riding: the ride's captains see everyone with phone numbers; registered riders see the confirmed riders.
        group.MapGet("/rides/{rideId:guid}/roster", async (Guid rideId, ClaimsPrincipal user,
                IQueryHandler<GetRideRosterQuery, RideRosterDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetRideRosterQuery(rideId, user.GetUserId(), user.IsInRole(Roles.Admin)), ct)).ToHttpResult(r => Results.Ok(r)));

        group.MapPost("/{registrationId:guid}/cancel", async (Guid registrationId, ClaimsPrincipal user,
                ICommandHandler<CancelRegistrationCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new CancelRegistrationCommand(registrationId, user.GetUserId()), ct)).ToHttpResult(Results.NoContent));
    }
}
