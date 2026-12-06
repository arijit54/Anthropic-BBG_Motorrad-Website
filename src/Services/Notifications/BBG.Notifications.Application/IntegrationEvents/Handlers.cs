using System.Globalization;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Contracts.Rides;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.IntegrationEvents;

internal static class Format
{
    public static string When(DateTimeOffset at) => at.ToString("ddd d MMM yyyy, HH:mm 'UTC'zzz", CultureInfo.InvariantCulture);
}

public sealed class RegistrationConfirmedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RideRegistrationConfirmed>
{
    public Task HandleAsync(RideRegistrationConfirmed e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync([e.MemberId], new NotificationMessage(
            e.EventId, NotificationCategory.RegistrationConfirmed,
            $"You're in: {e.RideTitle}",
            $"Your seat on \"{e.RideTitle}\" ({Format.When(e.RideStartsAt)}) is confirmed. See you at the meeting point!"),
            cancellationToken);
}

public sealed class RegistrationRejectedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RideRegistrationRejected>
{
    public Task HandleAsync(RideRegistrationRejected e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync([e.MemberId], new NotificationMessage(
            e.EventId, NotificationCategory.RegistrationRejected,
            string.IsNullOrEmpty(e.RideTitle) ? "Registration not accepted" : $"Registration not accepted: {e.RideTitle}",
            $"We couldn't reserve your seat. Reason: {e.Reason}"),
            cancellationToken);
}

public sealed class RideScheduledNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RideScheduled>
{
    public Task HandleAsync(RideScheduled e, CancellationToken cancellationToken) =>
        dispatcher.BroadcastAsync(new NotificationMessage(
            e.EventId, NotificationCategory.RideScheduled,
            $"New ride: {e.Title}",
            $"{e.MeetingPoint} → {e.Destination} on {Format.When(e.StartsAt)}. Registrations are open."),
            cancellationToken);
}

public sealed class RideCancelledNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RideCancelled>
{
    public Task HandleAsync(RideCancelled e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync(e.AffectedMemberIds, new NotificationMessage(
            e.EventId, NotificationCategory.RideCancelled,
            $"Ride cancelled: {e.Title}",
            $"The ride on {Format.When(e.StartsAt)} has been cancelled. Reason: {e.Reason}"),
            cancellationToken);
}
