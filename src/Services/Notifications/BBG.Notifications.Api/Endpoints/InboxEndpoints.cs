using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.UseCases;

namespace BBG.Notifications.Api.Endpoints;

internal sealed class InboxEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications").WithTags("Notifications").RequireAuthorization();

        group.MapGet("/me", async (bool? unreadOnly, int? take, ClaimsPrincipal user,
                IQueryHandler<ListMyNotificationsQuery, IReadOnlyList<NotificationDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListMyNotificationsQuery(user.GetUserId(), unreadOnly ?? false, take ?? 50), ct))
                .ToHttpResult(r => Results.Ok(r)));

        group.MapPost("/{notificationId:guid}/read", async (Guid notificationId, ClaimsPrincipal user,
                ICommandHandler<MarkNotificationReadCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new MarkNotificationReadCommand(notificationId, user.GetUserId()), ct)).ToHttpResult(Results.NoContent));
    }
}
