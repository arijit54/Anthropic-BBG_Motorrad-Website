using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using BBG.Members.Domain;

namespace BBG.Members.Api.Endpoints;

/// <summary>The rides a rider recorded (private to them) and the club's leaderboard (members only, of riders who chose to be on it).</summary>
internal sealed class RideLogEndpoints : IEndpointModule
{
    public sealed record LeaderboardRequest(bool Show);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var mine = app.MapGroup("/api/members/me/riding").WithTags("Ride logs").RequireAuthorization();

        mine.MapGet("/", async (ClaimsPrincipal user, IQueryHandler<GetRidingQuery, RidingDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetRidingQuery(user.GetUserId()), ct)).ToHttpResult(r => Results.Ok(r)));

        mine.MapPut("/rides/{id:guid}", async (Guid id, RideLog.Details body, ClaimsPrincipal user, ICommandHandler<SaveRideLogCommand, RidingDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new SaveRideLogCommand(user.GetUserId(), id, body), ct)).ToHttpResult(r => Results.Ok(r)));

        mine.MapDelete("/rides/{id:guid}", async (Guid id, ClaimsPrincipal user, ICommandHandler<RemoveRideLogCommand, RidingDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RemoveRideLogCommand(user.GetUserId(), id), ct)).ToHttpResult(r => Results.Ok(r)));

        mine.MapPut("/leaderboard", async (LeaderboardRequest body, ClaimsPrincipal user, ICommandHandler<ShowOnLeaderboardCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ShowOnLeaderboardCommand(user.GetUserId(), body.Show), ct)).ToHttpResult(() => Results.NoContent()));

        app.MapGet("/api/members/leaderboard", async (LeaderboardBy? by, string? period, ClaimsPrincipal user,
                IQueryHandler<GetLeaderboardQuery, IReadOnlyList<LeaderboardRowDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetLeaderboardQuery(user.GetUserId(), by ?? LeaderboardBy.Km, period), ct)).ToHttpResult(r => Results.Ok(r)))
            .WithTags("Ride logs").RequireAuthorization();
    }
}
