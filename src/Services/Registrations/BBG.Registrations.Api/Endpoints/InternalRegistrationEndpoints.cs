using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Registrations.Application.UseCases;

namespace BBG.Registrations.Api.Endpoints;

/// <summary>REST endpoints for other services only (service token required, not routed by the gateway).</summary>
internal sealed class InternalRegistrationEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/internal/registrations").WithTags("Internal").RequireAuthorization(Policies.Service);

        group.MapGet("/rides/{rideId:guid}/confirmed-members", async (Guid rideId,
                IQueryHandler<ListConfirmedRidersQuery, IReadOnlyList<Guid>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListConfirmedRidersQuery(rideId), ct)).ToHttpResult(ids => Results.Ok(ids)));

        // Account deletion: Identity calls this before it deletes the login.
        group.MapDelete("/members/{memberId:guid}", async (Guid memberId, ICommandHandler<EraseMemberDataCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new EraseMemberDataCommand(memberId), ct)).ToHttpResult(() => Results.NoContent()));
    }
}
