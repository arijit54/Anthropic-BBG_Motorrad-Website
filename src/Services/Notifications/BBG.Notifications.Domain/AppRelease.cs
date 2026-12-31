using System.Text.RegularExpressions;
using BBG.BuildingBlocks.Common.Results;

namespace BBG.Notifications.Domain;

/// <summary>A version of the Android app that riders' phones have been told about, so nobody is told twice.</summary>
public sealed partial class AppRelease
{
    /// <summary>Build numbers are the minutes since this moment (the android-apk workflow), so each tells its own age.</summary>
    private static readonly DateTimeOffset BuildEpoch = DateTimeOffset.FromUnixTimeSeconds(1767225600);
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    public const int MaxVersionLength = 20;

    private AppRelease() { } // EF Core

    public long Build { get; private set; }
    public string Version { get; private set; } = string.Empty;
    public DateTimeOffset AnnouncedAt { get; private set; }

    /// <summary>The same for every announcement of this build, so its inbox message comes once.</summary>
    public Guid EventId => new((int)Build, 0x4242, 0x4147, 0x41, 0x50, 0x50, 0x52, 0x45, 0x4C, 0x45, 0x41);

    /// <summary>Only a build made in the last day is news: an old release can't be announced again.</summary>
    public static Result<AppRelease> Announce(long build, string? version, DateTimeOffset now)
    {
        version = version?.Trim() ?? string.Empty;
        if (version.Length > MaxVersionLength || !VersionPattern().IsMatch(version)) return AppReleaseErrors.InvalidVersion;
        if (build <= 0 || build > int.MaxValue) return AppReleaseErrors.NotNew;
        var age = now - BuildEpoch.AddMinutes(build);
        if (age > MaxAge || age < TimeSpan.FromMinutes(-10)) return AppReleaseErrors.NotNew;
        return new AppRelease { Build = build, Version = version, AnnouncedAt = now };
    }

    /// <summary>The changes in a release's notes ("- one per line"), cut to what fits a message.</summary>
    public static IReadOnlyList<string> Changes(string? notes) =>
        [.. (notes ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal))
            .Select(l => l[2..].Trim()).Where(l => l.Length > 0).Select(l => l.Length > MaxChangeLength ? l[..(MaxChangeLength - 1)] + "…" : l).Take(MaxChanges)];

    private const int MaxChanges = 8, MaxChangeLength = 140;

    [GeneratedRegex(@"^[0-9]+(\.[0-9]+){0,3}\z")]
    private static partial Regex VersionPattern();
}

public static class AppReleaseErrors
{
    public static readonly Error InvalidVersion = Error.Validation("notifications.invalid_app_version", "The version must look like 1.8.");
    public static readonly Error NotNew = Error.Validation("notifications.app_release_not_new", "Only a build from the last 24 hours can be announced.");
    public static readonly Error NotPublished = Error.NotFound("notifications.app_release_not_published", "This version isn't published yet.");
    public static readonly Error NotDelivered = Error.Unavailable("notifications.app_release_not_delivered", "No phone could be reached. Try again in a minute.");
}
