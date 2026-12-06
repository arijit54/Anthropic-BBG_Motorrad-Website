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

public sealed class RegistrationWaitlistedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RideRegistrationWaitlisted>
{
    public Task HandleAsync(RideRegistrationWaitlisted e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync([e.MemberId], new NotificationMessage(
            e.EventId, NotificationCategory.RegistrationWaitlisted,
            $"You're on the waitlist (#{e.Position}): {e.RideTitle}",
            $"\"{e.RideTitle}\" ({Format.When(e.RideStartsAt)}) is full, so you're #{e.Position} in line. " +
            "If a seat frees up it's yours automatically, and we'll tell you straight away."),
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

/// <summary>
/// A captain changed a ride: tell the riders holding seats, but only about what changes their plans
/// (the time, the route or the name), not about a reworded description or more seats.
/// </summary>
public sealed class RideUpdatedNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RideUpdated>
{
    public Task HandleAsync(RideUpdated e, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        if (e.Changes.Contains(RideUpdatedChanges.StartTime)) lines.Add($"New start: {Format.When(e.StartsAt)}.");
        if (e.Changes.Contains(RideUpdatedChanges.Route)) lines.Add($"New route: {e.MeetingPoint} → {e.Destination}, {e.DistanceKm} km.");
        if (e.Changes.Contains(RideUpdatedChanges.Title)) lines.Add($"New name: \"{e.Title}\".");
        if (lines.Count == 0 || e.AffectedMemberIds.Count == 0) return Task.CompletedTask;

        return dispatcher.SendToMembersAsync(e.AffectedMemberIds, new NotificationMessage(
            e.EventId, NotificationCategory.RideUpdated,
            $"Ride changed: {e.Title}",
            string.Join("\n", lines) + "\nYour seat is still yours. Open the ride for the full plan."),
            cancellationToken);
    }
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
            $"{e.MemberName} raised SOS on \"{e.RideTitle}\" at {Format.When(e.RaisedAt)}.\n{where}{said}\nOpen the live map to respond.",
            new PushContent(
                $"{(string.IsNullOrEmpty(e.Message) ? "Needs help" : e.Message)} · {e.RideTitle}. " +
                (e.Latitude is null ? "No position shared. Tap for the live map." : "Tap to see where."),
                Links.LiveRide(e.RideId), Links.SosKey(e.AlertId))),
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
                : $"{e.ResolvedByName} closed {e.MemberName}'s SOS on \"{e.RideTitle}\".",
            // Same collapse key: on the phone this replaces the SOS alert instead of adding to it.
            new PushContent(
                e.ResolvedByRider ? $"All clear on {e.RideTitle}." : $"Closed by {e.ResolvedByName} · {e.RideTitle}.",
                Links.LiveRide(e.RideId), Links.SosKey(e.AlertId))),
            cancellationToken);
}

/// <summary>Paths in the website and app that a push notification opens.</summary>
internal static class Links
{
    public static string LiveRide(Guid rideId) => $"rides/{rideId}/live";

    /// <summary>32 characters: Web Push limits a topic to 32 URL-safe characters.</summary>
    public static string SosKey(Guid alertId) => alertId.ToString("N");
}
