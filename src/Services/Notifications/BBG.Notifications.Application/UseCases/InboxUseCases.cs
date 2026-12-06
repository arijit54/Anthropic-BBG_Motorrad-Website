using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.UseCases;

public sealed record ListMyNotificationsQuery(Guid MemberId, bool UnreadOnly, int Take = 50) : IQuery<IReadOnlyList<NotificationDto>>;

internal sealed class ListMyNotificationsHandler(INotificationReadModel readModel) : IQueryHandler<ListMyNotificationsQuery, IReadOnlyList<NotificationDto>>
{
    public async Task<Result<IReadOnlyList<NotificationDto>>> HandleAsync(ListMyNotificationsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<NotificationDto>>.Success(
            await readModel.ListForRecipientAsync(query.MemberId, query.UnreadOnly, Math.Clamp(query.Take, 1, 200), cancellationToken));
}

public sealed record MarkNotificationReadCommand(Guid NotificationId, Guid MemberId) : ICommand;

internal sealed class MarkNotificationReadHandler(INotificationRepository notifications, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<MarkNotificationReadCommand>
{
    public async Task<Result> HandleAsync(MarkNotificationReadCommand command, CancellationToken cancellationToken)
    {
        var notification = await notifications.GetAsync(command.NotificationId, cancellationToken);
        if (notification is null || notification.RecipientId != command.MemberId) return NotificationErrors.NotFound;

        notification.MarkAsRead(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
