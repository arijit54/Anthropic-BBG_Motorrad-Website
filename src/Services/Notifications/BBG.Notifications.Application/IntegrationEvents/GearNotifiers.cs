using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Gear;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.IntegrationEvents;

// Gear exchange: everything here goes to the rider who listed the gear, to the inbox (and e-mail). Not as push:
// the app's push channel is the SOS alarm, and a gear update is never urgent.

public sealed class GearListingApprovedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<GearListingApproved>
{
    public Task HandleAsync(GearListingApproved e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync([e.OwnerId], new NotificationMessage(
            e.EventId, NotificationCategory.GearListingApproved,
            $"Your gear is live: {e.Title}",
            $"A captain approved \"{e.Title}\". It's on the gear page now, and we'll tell you when a rider is interested."),
            cancellationToken);
}

public sealed class GearListingRejectedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<GearListingRejected>
{
    public Task HandleAsync(GearListingRejected e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync([e.OwnerId], new NotificationMessage(
            e.EventId, NotificationCategory.GearListingRejected,
            $"Gear listing needs changes: {e.Title}",
            $"A captain didn't approve \"{e.Title}\" yet. Reason: {e.Reason}\nChange the listing and it goes back for review."),
            cancellationToken);
}

public sealed class GearInterestNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<GearInterestShown>
{
    public Task HandleAsync(GearInterestShown e, CancellationToken cancellationToken)
    {
        var said = string.IsNullOrEmpty(e.Message) ? "" : $"\n\"{e.Message}\"";
        return dispatcher.SendToMembersAsync([e.OwnerId], new NotificationMessage(
            e.EventId, NotificationCategory.GearInterest,
            $"{e.InterestedName} is interested in your {e.Title}",
            $"{e.InterestedName} would like your \"{e.Title}\".{said}\nOpen My gear to see their number and get in touch."),
            cancellationToken);
    }
}
