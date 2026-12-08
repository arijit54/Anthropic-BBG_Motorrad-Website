using BBG.Web.UI.Api;

namespace BBG.Web.UI.Push;

public enum PushPermission
{
    /// <summary>This browser or device cannot receive push notifications.</summary>
    Unsupported,
    /// <summary>An iPhone or iPad in a browser tab: alerts work once the site is added to the Home Screen and opened from there.</summary>
    NeedsHomeScreen,
    /// <summary>This build has no push configuration (e.g. the app was built without Firebase settings).</summary>
    NotConfigured,
    /// <summary>Not asked yet.</summary>
    Prompt,
    Granted,
    /// <summary>The rider said no; only the device's settings can undo that.</summary>
    Denied
}

public sealed record PushSubscribeResult(PushRegistration? Registration, string? Problem);

/// <summary>
/// The device's push service, supplied by the host like the token store and the GPS: Web Push and a
/// service worker on the website, Firebase Cloud Messaging in the app.
/// </summary>
public interface IPushRegistrar
{
    /// <summary>"webpush" or "fcm": the platform the server must be able to send to.</summary>
    string Platform { get; }

    Task<PushPermission> GetPermissionAsync();

    /// <summary>This device's current registration, without prompting; null when it has none.</summary>
    Task<PushRegistration?> GetCurrentAsync();

    /// <summary>Asks for permission if needed and subscribes. <paramref name="webPushPublicKey"/> is the server's VAPID key (Web Push only).</summary>
    Task<PushSubscribeResult> SubscribeAsync(string? webPushPublicKey);

    /// <summary>Drops this device's registration locally.</summary>
    Task UnsubscribeAsync();

    /// <summary>Calls <paramref name="open"/> with a path (e.g. "rides/{id}/live") whenever the rider taps a notification.</summary>
    Task ListenForOpensAsync(Func<string, Task> open);
}
