using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Application.UseCases;

/// <summary>
/// Tells every Android phone with alerts on that a new version of the app is out, and leaves a message in its owner's
/// inbox for whoever misses the alert. The android-apk workflow asks for
/// this once the release is published. It needs no password: it only ever announces a release that really is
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

        // Read first: sending forgets phones that are gone.
        var owners = (await devices.ListForPlatformAsync(PushPlatform.Fcm, cancellationToken)).Select(d => d.MemberId).Distinct().ToList();
        var (sent, delivered) = await push.PushToPlatformAsync(PushPlatform.Fcm, "Update available",
            new PushContent($"BBG Motorrad {release.Value.Version} is out. Tap to update.", $"/app?update={release.Value.Build}", "app-update"),
            NotificationCategory.AppUpdate, cancellationToken);
        logger.LogInformation("App {Version} (build {Build}) announced to {Delivered} of {Sent} phones", release.Value.Version, release.Value.Build, delivered, sent);
        await PutInInboxAsync(release.Value, owners, cancellationToken);
        if (sent == 0 || delivered > 0) return Result.Success();

        await releases.ReleaseClaimAsync(release.Value, cancellationToken);
        return AppReleaseErrors.NotDelivered;
    }

    /// <summary>One message per rider, in place of the one about the version before. Safe to repeat.</summary>
    private async Task PutInInboxAsync(AppRelease release, List<Guid> owners, CancellationToken cancellationToken)
    {
        var source = release.EventId;
        await inbox.RemoveOlderAsync(NotificationCategory.AppUpdate, source, cancellationToken);
        foreach (var owner in owners)
        {
            if (await inbox.ExistsAsync(source, owner, cancellationToken)) continue;
            inbox.Add(Notification.Create(owner, source, NotificationCategory.AppUpdate, $"App version {release.Version} is available",
                "Open BBG Motorrad on your Android phone and tap “Update now” at the top of the page.", clock.GetUtcNow()));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
