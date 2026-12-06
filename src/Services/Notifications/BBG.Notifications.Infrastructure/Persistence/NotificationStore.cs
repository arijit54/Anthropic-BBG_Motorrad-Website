using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Notifications.Infrastructure.Persistence;

internal sealed class NotificationRepository(NotificationsDbContext db) : INotificationRepository
{
    public Task<Notification?> GetAsync(Guid notificationId, CancellationToken cancellationToken) =>
        db.Notifications.SingleOrDefaultAsync(n => n.Id == notificationId, cancellationToken);

    public Task<bool> ExistsAsync(Guid sourceEventId, Guid recipientId, CancellationToken cancellationToken) =>
        db.Notifications.AnyAsync(n => n.SourceEventId == sourceEventId && n.RecipientId == recipientId, cancellationToken);

    public void Add(Notification notification) => db.Notifications.Add(notification);
}

internal sealed class NotificationReadModel(NotificationsDbContext db) : INotificationReadModel
{
    public async Task<IReadOnlyList<NotificationDto>> ListForRecipientAsync(Guid recipientId, bool unreadOnly, int take, CancellationToken cancellationToken) =>
        await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == recipientId && (!unreadOnly || n.ReadAt == null))
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .Select(n => new NotificationDto(n.Id, n.Category.ToString(), n.Title, n.Body, n.CreatedAt, n.ReadAt != null))
            .ToListAsync(cancellationToken);
}
