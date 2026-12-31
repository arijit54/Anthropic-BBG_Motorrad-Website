using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Application.UseCases;

/// <summary>
/// Tells every Android phone with alerts on that a new version of the app is out, and leaves a message in its owner's
/// inbox for whoever misses the alert, both with what changed. The android-apk workflow asks for this once the release is published. It needs no password: it only ever announces a release that really is
/// published, is less than a day old and was not announced before.
/// </summary>
public sealed record AnnounceAppReleaseCommand(long Build, string? Version) : ICommand;

internal sealed class AnnounceAppReleaseHandler(
    IAppReleaseSource source,
    IAppReleaseRepository releases,
    PushNotificationChannel push,
    IPushDeviceRepository devices,
    INotificationRepository inbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<AnnounceAppReleaseHandler> logger) : ICommandHandler<AnnounceAppReleaseCommand>
{
    public async Task<Result> HandleAsync(AnnounceAppReleaseCommand command, CancellationToken cancellationToken)
    {
        var release = AppRelease.Announce(command.Build, command.Version, clock.GetUtcNow());
        if (release.IsFailure) return release.Error;
        if (!await source.IsPublishedAsync(command.Build, cancellationToken)) return AppReleaseErrors.NotPublished;
        if (!await releases.TryClaimAsync(release.Value, cancellationToken)) return Result.Success(); // riders know already

        var changes = AppRelease.Changes(await source.GetNotesAsync(command.Build, cancellationToken));
        // Read first: sending forgets phones that are gone.
        var owners = (await devices.ListForPlatformAsync(PushPlatform.Fcm, cancellationToken)).Select(d => d.MemberId).Distinct().ToList();
        var (sent, delivered) = await push.PushToPlatformAsync(PushPlatform.Fcm, "Update available",
            new PushContent(PushText(release.Value.Version, changes), $"/app?update={release.Value.Build}", "app-update"),
            NotificationCategory.AppUpdate, cancellationToken);
        logger.LogInformation("App {Version} (build {Build}) announced to {Delivered} of {Sent} phones", release.Value.Version, release.Value.Build, delivered, sent);
        await PutInInboxAsync(release.Value, changes, owners, cancellationToken);
        if (sent == 0 || delivered > 0) return Result.Success();

        await releases.ReleaseClaimAsync(release.Value, cancellationToken);
        return AppReleaseErrors.NotDelivered;
    }

    /// <summary>As many changes as fit a phone's notification.</summary>
    private static string PushText(string version, IReadOnlyList<string> changes)
    {
        var (text, shown) = ($"BBG Motorrad {version} is out.", 0);
        foreach (var change in changes.TakeWhile((c, i) => i == 0 || text.Length + c.Length < 200)) (text, shown) = ($"{text}\n• {change}", shown + 1);
        return text + (shown < changes.Count ? $"\n+ {changes.Count - shown} more" : "") + (shown == 0 ? " " : "\n") + "Tap to update.";
    }

    /// <summary>One message per rider, in place of the one about the version before. Safe to repeat.</summary>
    private async Task PutInInboxAsync(AppRelease release, IReadOnlyList<string> changes, List<Guid> owners, CancellationToken cancellationToken)
    {
        var source = release.EventId;
        await inbox.RemoveOlderAsync(NotificationCategory.AppUpdate, source, cancellationToken);
        var news = changes.Count == 0 ? "" : $"What's new:{string.Concat(changes.Select(c => $"\n• {c}"))}\n";
        foreach (var owner in owners)
        {
            if (await inbox.ExistsAsync(source, owner, cancellationToken)) continue;
            inbox.Add(Notification.Create(owner, source, NotificationCategory.AppUpdate, $"App version {release.Version} is available",
                news + "Open BBG Motorrad on your Android phone and tap “Update now” at the bottom of the screen.", clock.GetUtcNow()));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
