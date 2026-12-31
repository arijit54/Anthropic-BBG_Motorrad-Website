using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using BBG.Members.Domain;

namespace BBG.Members.Api.Endpoints;

/// <summary>The rider's own logbooks: fill-ups, odometer and reminders. Every change answers with the bike's logbook as it is now.</summary>
internal sealed class BikeLogEndpoints : IEndpointModule
{
    public sealed record OdometerRequest(int Km, DateOnly On);
    public sealed record DoneRequest(DateOnly On, int? Km);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/members/me/bike-logs", async (ClaimsPrincipal user, IQueryHandler<ListBikeLogsQuery, IReadOnlyList<BikeLogDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListBikeLogsQuery(user.GetUserId()), ct)).ToHttpResult(l => Results.Ok(l)))
            .WithTags("Bike logs").RequireAuthorization();

        var log = app.MapGroup("/api/members/me/bike-logs/{bike:guid}").WithTags("Bike logs").RequireAuthorization();

        log.MapPut("/odometer", (Guid bike, OdometerRequest body, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, today) => l.SetOdometer(body.Km, body.On, today), ct));

        log.MapPost("/fills", (Guid bike, FuelFill.Details body, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, today) => l.AddFill(body, today), ct));
        log.MapPut("/fills/{id:guid}", (Guid bike, Guid id, FuelFill.Details body, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, today) => l.UpdateFill(id, body, today), ct));
        log.MapDelete("/fills/{id:guid}", (Guid bike, Guid id, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, _) => l.RemoveFill(id), ct));

        log.MapPost("/reminders", (Guid bike, BikeReminder.Details body, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, today) => l.AddReminder(body, today), ct));
        log.MapPut("/reminders/{id:guid}", (Guid bike, Guid id, BikeReminder.Details body, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, today) => l.UpdateReminder(id, body, today), ct));
        log.MapDelete("/reminders/{id:guid}", (Guid bike, Guid id, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, _) => l.RemoveReminder(id), ct));
        log.MapPost("/reminders/{id:guid}/done", (Guid bike, Guid id, DoneRequest body, ClaimsPrincipal user, ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, CancellationToken ct) =>
            Change(handler, user, bike, (l, today) => l.MarkDone(id, body.On, body.Km, today), ct));
    }

    private static async Task<IResult> Change(ICommandHandler<ChangeBikeLogCommand, BikeLogDto> handler, ClaimsPrincipal user, Guid bike,
        Func<BikeLog, DateOnly, Result> change, CancellationToken ct) =>
        (await handler.HandleAsync(new ChangeBikeLogCommand(user.GetUserId(), bike, change), ct)).ToHttpResult(l => Results.Ok(l));
}
