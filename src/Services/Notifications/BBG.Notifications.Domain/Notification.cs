using BBG.BuildingBlocks.Common.Results;

namespace BBG.Notifications.Domain;

public enum NotificationCategory
{
    RegistrationConfirmed,
    RegistrationRejected,
    RideScheduled,
    RideCancelled,
    SosRaised,
    SosResolved,
    RideUpdated,
    RegistrationWaitlisted,
    GearListingApproved,
    GearListingRejected,
    GearInterest,
    SosAcknowledged,
    AppUpdate,
    RiderOverdue,
    RiderBackInContact,
    BikeReminder
}

/// <summary>An in-app notification in a member's inbox.</summary>
public sealed class Notification
{
    private Notification() { } // EF Core

    public Guid Id { get; private set; }
    public Guid RecipientId { get; private set; }
    /// <summary>The integration event that caused it; (SourceEventId, RecipientId) is unique so redelivery is harmless.</summary>
    public Guid SourceEventId { get; private set; }
    public NotificationCategory Category { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    public static Notification Create(Guid recipientId, Guid sourceEventId, NotificationCategory category, string title, string body, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        RecipientId = recipientId,
        SourceEventId = sourceEventId,
        Category = category,
        Title = title,
        Body = body,
        CreatedAt = now
    };

    public void MarkAsRead(DateTimeOffset now) => ReadAt ??= now;
}

public static class NotificationErrors
{
    public static readonly Error NotFound = Error.NotFound("notifications.not_found", "Notification not found.");
}
