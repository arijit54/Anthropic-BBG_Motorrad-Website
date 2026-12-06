using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Firebase.Messaging;

namespace BBG.Mobile.Platforms.Android.Push;

/// <summary>
/// Receives FCM messages. With the app in the background, Android shows SOS notifications itself
/// (on the "sos" channel, from the message's android settings); with the app open, they arrive here
/// and are shown the same way, so an alert is never silently swallowed.
/// </summary>
[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class BbgMessagingService : FirebaseMessagingService
{
    public const string LinkExtra = "link";

    public override void OnMessageReceived(RemoteMessage message)
    {
        var notification = message.GetNotification();
        var data = message.Data ?? new Dictionary<string, string>();
        var title = notification?.Title ?? (data.TryGetValue("title", out var t) ? t : "BBG MOTORRAD");
        var body = notification?.Body ?? (data.TryGetValue("body", out var b) ? b : "");
        data.TryGetValue("link", out var link);
        data.TryGetValue("collapseKey", out var tag);
        Show(this, title, body, link, tag);
    }

    /// <summary>
    /// The token changed (reinstall, restore, rotation). The app re-registers it at its next start
    /// (PushAlerts.SyncAsync), while the rider is signed in.
    /// </summary>
    // The binding marks the token callbacks and calls deprecated and binds no replacement; they are still how FCM tokens are delivered.
#pragma warning disable CS0672
    public override void OnNewToken(string token) { }
#pragma warning restore CS0672

    internal static void Show(Context context, string? title, string? body, string? link, string? tag)
    {
        var open = new Intent(context, typeof(MainActivity))
            .SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop)
            .PutExtra(LinkExtra, link ?? "");
        var pending = PendingIntent.GetActivity(context, (tag ?? "").GetHashCode(), open,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var notification = new NotificationCompat.Builder(context, FirebaseSetup.SosChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_sos)!
            .SetContentTitle(title)!
            .SetContentText(body)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(body))!
            .SetPriority(NotificationCompat.PriorityMax)!
            .SetCategory(NotificationCompat.CategoryAlarm)!
            .SetVisibility(NotificationCompat.VisibilityPublic)!
            .SetAutoCancel(true)!
            .SetContentIntent(pending)!
            .Build()!;

        NotificationManagerCompat.From(context)?.Notify(tag, 1, notification);
    }
}
