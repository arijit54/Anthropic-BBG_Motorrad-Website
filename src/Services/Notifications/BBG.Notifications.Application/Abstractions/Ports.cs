using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.Abstractions;

public sealed record RecipientContact(Guid MemberId, string FullName, string Email);

public sealed record NotificationMessage(Guid SourceEventId, NotificationCategory Category, string Title, string Body);

/// <summary>
/// One way of reaching a rider (in-app inbox, e-mail, later push/SMS/WhatsApp).
/// Add a channel by adding an implementation; nothing else changes (open/closed).
/// </summary>
public interface INotificationChannel
{
    string Name { get; }
    Task DeliverAsync(RecipientContact recipient, NotificationMessage message, CancellationToken cancellationToken);
}

/// <summary>Port to the Members service (REST) to resolve who to notify and how to reach them.</summary>
public interface IMemberContactDirectory
{
    /// <returns><c>null</c> when the member has no profile.</returns>
    Task<RecipientContact?> FindAsync(Guid memberId, CancellationToken cancellationToken);
    IAsyncEnumerable<RecipientContact> GetAllAsync(CancellationToken cancellationToken);
}

public interface IEmailSender
{
    Task SendAsync(string toAddress, string toName, string subject, string body, CancellationToken cancellationToken);
}

public interface INotificationRepository
{
    Task<Notification?> GetAsync(Guid notificationId, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(Guid sourceEventId, Guid recipientId, CancellationToken cancellationToken);
    void Add(Notification notification);
}

public sealed record NotificationDto(Guid Id, string Category, string Title, string Body, DateTimeOffset CreatedAt, bool IsRead);

public interface INotificationReadModel
{
    Task<IReadOnlyList<NotificationDto>> ListForRecipientAsync(Guid recipientId, bool unreadOnly, int take, CancellationToken cancellationToken);
}
