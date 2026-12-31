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

    public static string Ago(TimeSpan time) => time.TotalMinutes < 90
        ? $"{Math.Max(1, (int)Math.Round(time.TotalMinutes))} min"
        : string.Create(CultureInfo.InvariantCulture, $"{time.TotalHours:0.#} hours");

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
public sealed class SosRaisedNotifier(INotificationDispatcher dispatcher, SosRinger ringer) : IIntegrationEventHandler<SosRaised>
{
    public async Task HandleAsync(SosRaised e, CancellationToken cancellationToken)
    {
        var where = e is { Latitude: { } lat, Longitude: { } lon }
            ? $"Location: {Format.MapLink(lat, lon)}"
            : "Location: not available (no GPS fix). Check the live map for their last position.";
        var said = string.IsNullOrEmpty(e.Message) ? "" : $"\nMessage: \"{e.Message}\"";
        // They may have moved, or been helped, since: responders must know the position is that old.
        var late = e.PressedAt is { } pressed ? $"\nPressed {Format.Ago(e.RaisedAt - pressed)} before it could be sent: the phone had no signal." : "";

        var title = $"SOS: {e.MemberName} needs help";
        var push = new PushContent(
            $"{(string.IsNullOrEmpty(e.Message) ? "Needs help" : e.Message)} · {e.RideTitle}. " +
            (e.PressedAt is { } at ? $"Pressed {Format.Ago(e.RaisedAt - at)} ago, no signal until now. " : "") +
            (e.Latitude is null ? "No position shared. Tap for the live map." : "Tap to see where."),
            Links.LiveRide(e.RideId), Links.SosKey(e.AlertId), Ring: true);
        var ring = await ringer.RingAsync(e.AlertId, e.RaisedAt, e.RecipientIds, title, push, cancellationToken);

        await dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
            e.EventId, NotificationCategory.SosRaised,
            title,
            $"{e.MemberName} raised SOS on \"{e.RideTitle}\" at {Format.When(e.RaisedAt)}.\n{where}{said}{late}\nOpen the live map to respond.",
            push with { Ring = ring }),
            cancellationToken);
    }
}

/// <summary>Someone is on the way: every phone stops ringing and says who.</summary>
public sealed class SosAcknowledgedNotifier(INotificationDispatcher dispatcher, SosRinger ringer) : IIntegrationEventHandler<SosAcknowledged>
{
    public async Task HandleAsync(SosAcknowledged e, CancellationToken cancellationToken)
    {
        await ringer.SilenceAsync(e.AlertId, cancellationToken);
        await dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
            e.EventId, NotificationCategory.SosAcknowledged,
            $"{e.AcknowledgedByName} is helping {e.MemberName}",
            $"{e.AcknowledgedByName} is responding to {e.MemberName}'s SOS on \"{e.RideTitle}\". Open the live map to follow or help too.",
            // Same collapse key: replaces the ringing alert.
            new PushContent($"Responding to the SOS on {e.RideTitle}. Tap for the live map.", Links.LiveRide(e.RideId), Links.SosKey(e.AlertId))),
            cancellationToken);
    }
}

public sealed class SosResolvedNotifier(INotificationDispatcher dispatcher, SosRinger ringer) : IIntegrationEventHandler<SosResolved>
{
    public async Task HandleAsync(SosResolved e, CancellationToken cancellationToken)
    {
        await ringer.SilenceAsync(e.AlertId, cancellationToken);
        await dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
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
}

/// <summary>
/// Silence is not an emergency by itself (hills, a flat battery), so this informs without ringing. It names who to ask
/// about and where they last were, since out there the leader may have to turn back.
/// </summary>
public sealed class RidersOverdueNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RidersOverdue>
{
    public Task HandleAsync(RidersOverdue e, CancellationToken cancellationToken)
    {
        var title = e.Riders.Count == 1 ? $"{e.Riders[0].Name} hasn't been heard from" : $"{e.Riders.Count} riders haven't been heard from";
        var push = string.Join(", ", e.Riders.Select(r => $"{r.Name}: {Format.Ago(e.At - r.LastHeardAt)}"));
        var body = string.Join("\n", e.Riders.Select(r => $"{r.Name}: last heard from {Format.Ago(e.At - r.LastHeardAt)} ago, at {Format.MapLink(r.Latitude, r.Longitude)}"));
        return dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
            e.EventId, NotificationCategory.RiderOverdue, title,
            $"{body}\nThey may only be out of coverage. Try calling, and ask riders near them on \"{e.RideTitle}\".",
            new PushContent($"{(e.Riders.Count == 1 ? $"Silent for {Format.Ago(e.At - e.Riders[0].LastHeardAt)}" : push)}. Maybe no coverage: check on them. Tap for the last position.",
                Links.LiveRide(e.RideId), Links.OverdueKey(e.RideId))),
            cancellationToken);
    }
}

public sealed class RiderBackInContactNotifier(INotificationDispatcher dispatcher) : IIntegrationEventHandler<RiderBackInContact>
{
    public Task HandleAsync(RiderBackInContact e, CancellationToken cancellationToken) =>
        dispatcher.SendToMembersAsync(e.RecipientIds, new NotificationMessage(
            e.EventId, NotificationCategory.RiderBackInContact,
            $"{e.MemberName} is back in contact",
            $"{e.MemberName}'s phone is reporting again on \"{e.RideTitle}\".",
            new PushContent($"Reporting again on {e.RideTitle}. Tap for the live map.", Links.LiveRide(e.RideId), Links.OverdueKey(e.MemberId))),
            cancellationToken);
}

/// <summary>Paths in the website and app that a push notification opens.</summary>
internal static class Links
{
    public static string LiveRide(Guid rideId) => $"rides/{rideId}/live";

    /// <summary>Also within 32 characters.</summary>
    public static string OverdueKey(Guid id) => $"{id:N}"[..24] + "-overdue";

    /// <summary>32 characters: Web Push limits a topic to 32 URL-safe characters.</summary>
    public static string SosKey(Guid alertId) => alertId.ToString("N");
}
