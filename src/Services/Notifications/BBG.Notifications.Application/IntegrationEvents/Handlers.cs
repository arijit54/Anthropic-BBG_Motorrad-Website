using System.Globalization;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Contracts.Rides;
using BBG.Contracts.Tracking;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.IntegrationEvents;

internal static class Format
{
    public static string When(DateTimeOffset at) => at.ToString("ddd d MMM yyyy, HH:mm 'UTC'zzz", CultureInfo.InvariantCulture);

    /// <summary>A link any phone opens in its maps app.</summary>
    public static string MapLink(double latitude, double longitude) =>
        string.Create(CultureInfo.InvariantCulture, $"https://maps.google.com/?q={latitude:0.######},{longitude:0.######}");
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

/// <summary>An emergency on a ride: tell the leader and every other confirmed rider, with where it is.</summary>
public sealed class SosRaisedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<SosRaised>
{
    public Task HandleAsync(SosRaised e, CancellationToken cancellationToken)
    {
        var where = e is { Latitude: { } lat, Longitude: { } lon }
            ? $"Location: {Format.MapLink(lat, lon)}"
            : "Location: not available (no GPS fix). Check the live map for their last position.";
        var said = string.IsNullOrEmpty(e.Message) ? "" : $"\nMessage: \"{e.Message}\"";

        return dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
            e.EventId, NotificationCategory.SosRaised,
            $"SOS: {e.MemberName} needs help",
            $"{e.MemberName} raised SOS on \"{e.RideTitle}\" at {Format.When(e.RaisedAt)}.\n{where}{said}\nOpen the live map to respond."),
            cancellationToken);
    }
}

public sealed class SosResolvedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<SosResolved>
{
    public Task HandleAsync(SosResolved e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
            e.EventId, NotificationCategory.SosResolved,
            e.ResolvedByRider ? $"{e.MemberName} is safe" : $"SOS closed: {e.MemberName}",
            e.ResolvedByRider
                ? $"{e.MemberName} marked themselves safe on \"{e.RideTitle}\"."
                : $"{e.ResolvedByName} closed {e.MemberName}'s SOS on \"{e.RideTitle}\"."),
            cancellationToken);
}
