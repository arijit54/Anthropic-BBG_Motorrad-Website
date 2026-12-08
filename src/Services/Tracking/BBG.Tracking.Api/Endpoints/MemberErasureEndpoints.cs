using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Tracking.Application.UseCases;

namespace BBG.Tracking.Api.Endpoints;

/// <summary>Account deletion: Identity calls this for each service before it deletes the login (service token only).</summary>
internal sealed class MemberErasureEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapDelete("/internal/tracking/members/{memberId:guid}", async (Guid memberId, ICommandHandler<EraseMemberDataCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new EraseMemberDataCommand(memberId), ct)).ToHttpResult(() => Results.NoContent()))
            .WithTags("Internal")
            .RequireAuthorization(Policies.Service);
}
