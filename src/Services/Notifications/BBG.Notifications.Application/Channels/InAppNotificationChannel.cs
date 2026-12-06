using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.Channels;

internal sealed class InAppNotificationChannel(INotificationRepository notifications, IUnitOfWork unitOfWork, TimeProvider clock) : INotificationChannel
{
    public string Name => "in-app";

    public async Task DeliverAsync(RecipientContact recipient, NotificationMessage message, CancellationToken cancellationToken)
    {
        if (await notifications.ExistsAsync(message.SourceEventId, recipient.MemberId, cancellationToken)) return;

        notifications.Add(Notification.Create(recipient.MemberId, message.SourceEventId, message.Category, message.Title, message.Body, clock.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
