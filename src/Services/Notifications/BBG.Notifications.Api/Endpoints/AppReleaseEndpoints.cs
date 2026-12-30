using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.Notifications.Application.UseCases;

namespace BBG.Notifications.Api.Endpoints;

/// <summary>The android-apk workflow calls this after publishing a version; see <see cref="AnnounceAppReleaseCommand"/> for why it is open.</summary>
internal sealed class AppReleaseEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapPost("/api/notifications/app-releases", async (AnnounceAppReleaseCommand command, ICommandHandler<AnnounceAppReleaseCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(command, ct)).ToHttpResult(() => Results.NoContent()))
            .WithTags("App releases")
            .AllowAnonymous();
}
