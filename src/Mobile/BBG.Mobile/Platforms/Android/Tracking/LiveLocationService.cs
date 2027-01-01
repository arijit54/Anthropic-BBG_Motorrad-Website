using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using AndroidX.Core.App;

namespace BBG.Mobile.Platforms.Android.Tracking;

/// <summary>
/// Lets a live ride go on with the phone locked or another app open. It does nothing itself: while this foreground
/// service and its notification are there, Android goes on giving the app the GPS and time to run, so
/// <see cref="Services.MauiLocationSource"/> and whoever listens to it carry on as if the app were open. It lasts exactly
/// as long as somebody listens, and goes when the rider closes the app.
/// </summary>
/// <remarks>Main thread only. Not starting is no error: then it works as before, with the app open.</remarks>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeLocation)]
public sealed class LiveLocationService : Service
{
    private const string ChannelId = "live-ride";
    private const int NotificationId = 8;
    private static readonly TimeSpan LongestRide = TimeSpan.FromHours(20);

    private static bool _wanted, _inFront;
    private PowerManager.WakeLock? _awake;

    /// <summary>This phone refused; the app has to stay open.</summary>
    public static bool Refused { get; private set; }

    public static void Start(Context context)
    {
        if (_wanted) return;
        (_wanted, Refused) = (true, false);
        try
        {
            var intent = new Intent(context, typeof(LiveLocationService));
            if (OperatingSystem.IsAndroidVersionAtLeast(26)) context.StartForegroundService(intent);
            else context.StartService(intent);
        }
        catch (Java.Lang.Exception ex) { Refuse(ex); } // asked for while the app was not open
    }

    public static void Stop(Context context)
    {
        _wanted = false;
        // One that is still starting ends itself: Android closes an app whose service is stopped before it has shown its notification.
        if (_inFront) context.StopService(new Intent(context, typeof(LiveLocationService)));
    }

    private static void Refuse(Java.Lang.Exception ex)
    {
        (_wanted, Refused) = (false, true);
        global::Android.Util.Log.Warn("BBG", $"Live location only works with the app open: {ex.Message}");
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            ServiceCompat.StartForeground(this, NotificationId, BuildNotification(),
                OperatingSystem.IsAndroidVersionAtLeast(29) ? (int)ForegroundService.TypeLocation : 0);
            _inFront = true;
            if (!_wanted) StopSelf();
            else if (_awake is null)
            {
                _awake = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "BBG:live")!;
                _awake.Acquire((long)LongestRide.TotalMilliseconds);
            }
        }
        catch (Java.Lang.Exception ex)
        {
            Refuse(ex);
            StopSelf();
        }
        return StartCommandResult.NotSticky;
    }

    /// <summary>Swiped away: the rider is done, and nobody would be left to end this.</summary>
    public override void OnTaskRemoved(Intent? rootIntent)
    {
        StopSelf();
        base.OnTaskRemoved(rootIntent);
    }

    public override void OnDestroy()
    {
        (_wanted, _inFront) = (false, false);
        if (_awake is { IsHeld: true }) _awake.Release();
        _awake = null;
        base.OnDestroy();
    }

    private Notification BuildNotification()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var channel = new NotificationChannel(ChannelId, "Live ride", NotificationImportance.Low) { Description = "Shown while the app uses your location on a live ride" };
            channel.SetShowBadge(false);
            ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(channel);
        }

        // Only brings the app back: opening a page here would leave the live one, and end the sharing with it.
        var open = new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        return new NotificationCompat.Builder(this, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_ride)!
            .SetContentTitle("Live ride")!
            .SetContentText("Your location goes on with the phone locked. Tap to open.")!
            .SetUsesChronometer(true)!
            .SetOngoing(true)!
            .SetPriority(NotificationCompat.PriorityLow)!
            .SetCategory(NotificationCompat.CategoryService)!
            .SetForegroundServiceBehavior(NotificationCompat.ForegroundServiceImmediate)!
            .SetContentIntent(PendingIntent.GetActivity(this, NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable))!
            .Build()!;
    }
}
