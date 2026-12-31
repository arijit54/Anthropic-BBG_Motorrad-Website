using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.Abstractions;

public sealed record RecipientContact(Guid MemberId, string FullName, string Email);

/// <param name="Push">Set only for messages worth interrupting someone for (SOS); others never become push notifications.</param>
public sealed record NotificationMessage(Guid SourceEventId, NotificationCategory Category, string Title, string Body, PushContent? Push = null);

/// <summary>
/// The push version of a message: a short body, where tapping it leads (a path in the website and app),
/// and a key that makes a later message replace this one on the device (e.g. "Asha is safe" replaces her SOS).
/// </summary>
/// <param name="Ring">Keep sounding until the rider reacts or a later message replaces it (an unanswered SOS).</param>
public sealed record PushContent(string Body, string Link, string CollapseKey, bool Ring = false);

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

/// <summary>A reminder from a rider's garage that is due, or will be soon. The notice id stays the same until the next one.</summary>
/// <param name="Stage">"Soon" or "Due".</param>
public sealed record DueBikeReminder(
    Guid NoticeId, Guid MemberId, Guid MotorcycleId, string Bike, string Kind, string? Label, string Stage, DateOnly? DueOn, int? DaysLeft, int? KmLeft);

/// <summary>Port to the Members service (REST), which keeps the bikes' logbooks.</summary>
public interface IBikeReminderSource
{
    Task<IReadOnlyList<DueBikeReminder>> ListDueAsync(CancellationToken cancellationToken);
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

    /// <summary>Deletes everyone's notifications of a kind except those from one event, at once.</summary>
    Task RemoveOlderAsync(NotificationCategory category, Guid exceptSourceEventId, CancellationToken cancellationToken);
}

public sealed record NotificationDto(Guid Id, string Category, string Title, string Body, DateTimeOffset CreatedAt, bool IsRead);

public interface INotificationReadModel
{
    Task<IReadOnlyList<NotificationDto>> ListForRecipientAsync(Guid recipientId, bool unreadOnly, int take, CancellationToken cancellationToken);
}

// ---------- Push notifications ----------

public interface IPushDeviceRepository
{
    Task<PushDevice?> FindByTokenAsync(string token, CancellationToken cancellationToken);
    Task<IReadOnlyList<PushDevice>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PushDevice>> ListForPlatformAsync(PushPlatform platform, CancellationToken cancellationToken);
    void Add(PushDevice device);
    void Remove(PushDevice device);
}

/// <summary>What a push service is asked to show.</summary>
public sealed record PushPayload(string Title, string Body, string Link, string CollapseKey, NotificationCategory Category, bool Ring = false);

public enum PushOutcome
{
    Delivered,
    /// <summary>The device uninstalled the app, revoked permission or the token expired: forget it.</summary>
    DeviceGone,
    /// <summary>A temporary problem; the in-app inbox still has the message.</summary>
    Failed
}

/// <summary>One push service (FCM, Web Push). Add a platform by adding an implementation.</summary>
public interface IPushSender
{
    PushPlatform Platform { get; }
    Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken cancellationToken);
}

/// <summary>What clients need to subscribe: the Web Push (VAPID) public key, when Web Push is set up.</summary>
public sealed record PushConfigDto(string? WebPushPublicKey, IReadOnlyList<string> Platforms);

public interface IPushConfiguration
{
    PushConfigDto Describe();
}

/// <summary>Deletes everything this service stores about one member. Safe to repeat.</summary>
public interface IMemberDataEraser
{
    Task EraseAsync(Guid memberId, CancellationToken cancellationToken);
}

// ---------- App releases ----------

public interface IAppReleaseRepository
{
    /// <returns>False when this build, or a newer one, was announced before (also by a request running at the same time).</returns>
    Task<bool> TryClaimAsync(AppRelease release, CancellationToken cancellationToken);

    /// <summary>Forgets a claim whose announcement reached nobody, so it can be tried again.</summary>
    Task ReleaseClaimAsync(AppRelease release, CancellationToken cancellationToken);
}

/// <summary>Where the app's versions are published (the repository's GitHub Releases).</summary>
public interface IAppReleaseSource
{
    Task<bool> IsPublishedAsync(long build, CancellationToken cancellationToken);

    /// <summary>What changed, one "- line" each; null when the release doesn't say.</summary>
    Task<string?> GetNotesAsync(long build, CancellationToken cancellationToken);
}
