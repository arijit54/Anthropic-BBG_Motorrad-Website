using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.UseCases;

namespace BBG.Notifications.Api.Endpoints;

/// <summary>Devices opt in to push (SOS alerts) here. Tokens travel in request bodies, never in URLs, so they stay out of access logs.</summary>
internal sealed class PushEndpoints : IEndpointModule
{
    public sealed record RegisterDeviceRequest(string Platform, string Token, string? P256dh, string? Auth);
    public sealed record UnregisterDeviceRequest(string Token);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications/push").WithTags("Push notifications").RequireAuthorization();

        group.MapGet("/config", async (IQueryHandler<GetPushConfigQuery, PushConfigDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetPushConfigQuery(), ct)).ToHttpResult(r => Results.Ok(r)));

        group.MapPut("/devices", async (RegisterDeviceRequest body, ClaimsPrincipal user,
                ICommandHandler<RegisterPushDeviceCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RegisterPushDeviceCommand(user.GetUserId(), body.Platform ?? "", body.Token ?? "", body.P256dh, body.Auth), ct))
                .ToHttpResult(Results.NoContent));

        group.MapPost("/devices/unregister", async (UnregisterDeviceRequest body, ClaimsPrincipal user,
                ICommandHandler<UnregisterPushDeviceCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new UnregisterPushDeviceCommand(user.GetUserId(), body.Token ?? ""), ct)).ToHttpResult(Results.NoContent));
    }
}
