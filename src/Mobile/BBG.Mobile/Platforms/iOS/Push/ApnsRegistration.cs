using BBG.Mobile.Services;
using Foundation;
using UIKit;
using UserNotifications;

namespace BBG.Mobile.Platforms.iOS.Push;

/// <summary>
/// Asks iOS for this install's APNs device token. iOS answers through the app delegate, so a request
/// waits here for <see cref="Received"/> or <see cref="Failed"/>.
/// </summary>
internal static class ApnsRegistration
{
    private static readonly Lock Gate = new();
    private static TaskCompletionSource<string>? _pending;

    public static async Task<string> RequestTokenAsync()
    {
        TaskCompletionSource<string> pending;
        lock (Gate) pending = _pending ??= new(TaskCreationOptions.RunContinuationsAsynchronously);

        await MainThread.InvokeOnMainThreadAsync(UIApplication.SharedApplication.RegisterForRemoteNotifications);
        try
        {
            return await pending.Task.WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            lock (Gate) if (ReferenceEquals(_pending, pending)) _pending = null;
        }
    }

    public static void Received(NSData deviceToken)
    {
        var hex = Convert.ToHexStringLower(deviceToken.ToArray());
        lock (Gate) _pending?.TrySetResult(hex);
    }

    public static void Failed(NSError error)
    {
        lock (Gate) _pending?.TrySetException(new InvalidOperationException(error.LocalizedDescription));
    }
}

/// <summary>
/// Shows SOS alerts even while the app is open, and opens the alert's page when it is tapped (the
/// "link" the Notifications service puts next to "aps").
/// </summary>
internal sealed class AlertTaps : UNUserNotificationCenterDelegate
{
    public static readonly AlertTaps Instance = new();

    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification,
        Action<UNNotificationPresentationOptions> completionHandler) =>
        completionHandler(UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.List | UNNotificationPresentationOptions.Sound);

    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
    {
        if (response.IsDefaultAction && response.Notification.Request.Content.UserInfo["link"] is NSString link)
        {
            PushLinks.Publish(link.ToString());
        }
        completionHandler();
    }
}
