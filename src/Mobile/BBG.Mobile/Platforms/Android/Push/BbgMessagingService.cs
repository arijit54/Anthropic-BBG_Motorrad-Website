using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Firebase.Messaging;

namespace BBG.Mobile.Platforms.Android.Push;

/// <summary>
/// Receives FCM messages, also when the app is closed (they carry data only, so Android leaves showing them to
/// us). An unanswered SOS rings on a loop until the rider touches the notification or a later message
/// ("Vikram is helping Asha") replaces it.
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
        Show(this, title, body, link, tag, ring: data.TryGetValue("ring", out var ring) && ring == "true",
            calm: data.TryGetValue("kind", out var kind) && kind == "BikeReminder" ? FirebaseSetup.BikeChannelId
                : data.TryGetValue("category", out var category) && category == "AppUpdate" ? FirebaseSetup.UpdatesChannelId : null);
    }

    /// <summary>
    /// The token changed (reinstall, restore, rotation). The app re-registers it at its next start
    /// (PushAlerts.SyncAsync), while the rider is signed in.
    /// </summary>
    // The binding marks the token callbacks and calls deprecated and binds no replacement; they are still how FCM tokens are delivered.
#pragma warning disable CS0672
    public override void OnNewToken(string token) { }
#pragma warning restore CS0672

    /// <param name="calm">The channel of an everyday message; null for anything about an SOS.</param>
    internal static void Show(Context context, string? title, string? body, string? link, string? tag, bool ring, string? calm)
    {
        var open = new Intent(context, typeof(MainActivity))
            .SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop)
            .PutExtra(LinkExtra, link ?? "");
        var pending = PendingIntent.GetActivity(context, (tag ?? "").GetHashCode(), open,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var notification = new NotificationCompat.Builder(context, ring ? FirebaseSetup.SosAlarmChannelId : calm ?? FirebaseSetup.SosChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_sos)!
            .SetContentTitle(title)!
            .SetContentText(body)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(body))!
            .SetPriority(calm is not null ? NotificationCompat.PriorityHigh : NotificationCompat.PriorityMax)!
            .SetCategory(calm is not null ? NotificationCompat.CategoryRecommendation : NotificationCompat.CategoryAlarm)!
            .SetVisibility(NotificationCompat.VisibilityPublic)!
            .SetAutoCancel(true)!
            .SetContentIntent(pending)!
            .Build()!;
        if (ring)
        {
            notification.Flags |= NotificationFlags.Insistent; // Android repeats the sound and vibration
            // Android 7 has no channels: the sound comes from the notification itself.
#pragma warning disable CS0618, CA1422
            if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                notification.Sound = FirebaseSetup.AlarmSound(context);
                notification.AudioStreamType = global::Android.Media.Stream.Alarm;
            }
#pragma warning restore CS0618, CA1422
        }

        var manager = NotificationManagerCompat.From(context);
        manager?.Cancel(tag, 1); // ends the ringing of the alert this one replaces
        manager?.Notify(tag, 1, notification);
    }
}
