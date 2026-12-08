using BBG.BuildingBlocks.Common.Results;

namespace BBG.Notifications.Domain;

public enum PushPlatform
{
    /// <summary>Firebase Cloud Messaging: the Android app.</summary>
    Fcm,
    /// <summary>Standard Web Push (VAPID): the website, through the browser's push service.</summary>
    WebPush,
    /// <summary>Apple Push Notification service, directly: the iPhone and iPad app.</summary>
    Apns
}

/// <summary>
/// A phone or browser that has asked for push notifications for a member. The token (an FCM
/// registration token, an APNs device token, or a Web Push endpoint URL) identifies the device; if another member signs
/// in on the same device, it moves to them, so a shared phone never gets someone else's alerts.
/// </summary>
public sealed class PushDevice
{
    public const int MaxTokenLength = 2048;
    public const int MaxDevicesPerMember = 10;

    /// <summary>
    /// Web Push endpoints are URLs the server will POST to, so only the browsers' own push services
    /// are accepted (no server-side request forgery through a crafted "endpoint").
    /// </summary>
    public static readonly IReadOnlyList<string> WebPushHosts =
    [
        "fcm.googleapis.com",                // Chrome, Edge, Opera, Samsung Internet
        "updates.push.services.mozilla.com", // Firefox
        "web.push.apple.com",                // Safari
        ".notify.windows.com",               // legacy Edge (suffix match)
        ".push.apple.com"                    // suffix match
    ];

    private PushDevice() { } // EF Core

    public Guid Id { get; private set; }
    public Guid MemberId { get; private set; }
    public PushPlatform Platform { get; private set; }
    public string Token { get; private set; } = string.Empty;
    /// <summary>Web Push only: the browser's public key and auth secret for payload encryption.</summary>
    public string? P256dh { get; private set; }
    public string? Auth { get; private set; }
    public DateTimeOffset RegisteredAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    public static Result<PushDevice> Register(Guid memberId, PushPlatform platform, string? token, string? p256dh, string? auth, DateTimeOffset now)
    {
        var problem = Validate(platform, token, p256dh, auth);
        if (problem is not null) return problem;

        return new PushDevice
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            Platform = platform,
            Token = token!.Trim(),
            P256dh = platform == PushPlatform.WebPush ? p256dh : null,
            Auth = platform == PushPlatform.WebPush ? auth : null,
            RegisteredAt = now,
            LastSeenAt = now
        };
    }

    /// <summary>The same device registered again: possibly by another member, possibly with new keys.</summary>
    public Result Refresh(Guid memberId, string? p256dh, string? auth, DateTimeOffset now)
    {
        var problem = Validate(Platform, Token, p256dh, auth);
        if (problem is not null) return problem;

        MemberId = memberId;
        if (Platform == PushPlatform.WebPush) (P256dh, Auth) = (p256dh, auth);
        LastSeenAt = now;
        return Result.Success();
    }

    private static Error? Validate(PushPlatform platform, string? token, string? p256dh, string? auth)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength) return PushErrors.InvalidDevice;
        if (platform == PushPlatform.Apns) return IsApnsToken(token.Trim()) ? null : PushErrors.InvalidDevice;
        if (platform != PushPlatform.WebPush) return null;

        if (!Uri.TryCreate(token.Trim(), UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps || !endpoint.IsDefaultPort
            || !WebPushHosts.Any(h => h.StartsWith('.') ? endpoint.Host.EndsWith(h, StringComparison.OrdinalIgnoreCase) : endpoint.Host.Equals(h, StringComparison.OrdinalIgnoreCase)))
        {
            return PushErrors.UnknownPushService;
        }

        return string.IsNullOrWhiteSpace(p256dh) || string.IsNullOrWhiteSpace(auth) || p256dh.Length > 200 || auth.Length > 100
            ? PushErrors.InvalidDevice
            : null;
    }

    /// <summary>
    /// An APNs device token in hex (32 bytes today; Apple says the length may grow). It becomes part of
    /// the request path to Apple, so nothing but hex digits gets through.
    /// </summary>
    public static bool IsApnsToken(string token) =>
        token.Length is >= 64 and <= 200 && token.Length % 2 == 0 && token.All(char.IsAsciiHexDigit);
}

public static class PushErrors
{
    public static readonly Error InvalidDevice = Error.Validation("notifications.invalid_push_device", "The push registration is incomplete or invalid.");
    public static readonly Error UnknownPushService = Error.Validation("notifications.unknown_push_service", "Push notifications are only supported through the browser's own push service.");
    public static readonly Error UnknownPlatform = Error.Validation("notifications.unknown_push_platform", "Platform must be 'fcm', 'apns' or 'webpush'.");
}
