using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Locations;
using Android.OS;
using Android.Runtime;
using AndroidX.Core.App;
using BBG.Mobile.Platforms.Android.Push;
using BBG.Web.UI.Riding;
using Location = Android.Locations.Location;

namespace BBG.Mobile.Platforms.Android.Riding;

/// <summary>
/// Records the ride with the screen off or another app open: a foreground service, which Android lets use the GPS because
/// the rider started it from the app, and whose notification shows all the while that it is recording. It ends with the
/// ride. Should Android end it, the pages start it again when the rider next opens the app.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeLocation)]
public sealed class RideRecordingService : Service, ILocationListener
{
    private const string ChannelId = "ride-recording";
    private const int NotificationId = 7;
    private static readonly TimeSpan LongestRide = TimeSpan.FromHours(20);

    private HandlerThread? _thread;
    private PowerManager.WakeLock? _awake;

    /// <summary>Set as soon as the start is asked for, so a page that looks at once sees it.</summary>
    public static bool IsRunning { get; private set; }
    public static string? Problem { get; private set; }

    public static void Start(Context context)
    {
        var intent = new Intent(context, typeof(RideRecordingService));
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) context.StartForegroundService(intent);
        else context.StartService(intent);
        (IsRunning, Problem) = (true, null);
    }

    public static void Stop(Context context)
    {
        IsRunning = false;
        context.StopService(new Intent(context, typeof(RideRecordingService)));
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            ServiceCompat.StartForeground(this, NotificationId, BuildNotification(),
                OperatingSystem.IsAndroidVersionAtLeast(29) ? (int)ForegroundService.TypeLocation : 0);
            Listen();
        }
        catch (Java.Lang.Exception ex)
        {
            (IsRunning, Problem) = (false, "This phone doesn't let BBG Motorrad record. Allow precise location in your phone's settings.");
            global::Android.Util.Log.Warn("BBG", $"Ride recording didn't start: {ex.Message}");
            StopSelf();
        }
        // Started by Android instead of the rider it would get no GPS.
        return StartCommandResult.NotSticky;
    }

    private void Listen()
    {
        if (_thread is not null) return;
        var locations = (LocationManager)GetSystemService(LocationService)!;
        _thread = new HandlerThread("ride-recording");
        _thread.Start();
        _awake = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "BBG:ride")!;
        _awake.Acquire((long)LongestRide.TotalMilliseconds);
        locations.RequestLocationUpdates(LocationManager.GpsProvider, 1000, 0f, this, _thread.Looper);
        if (!locations.IsProviderEnabled(LocationManager.GpsProvider)) OnProviderDisabled(LocationManager.GpsProvider);
    }

    public void OnLocationChanged(Location l)
    {
        Problem = null;
        RideTapeFile.Add(new RideFix(DateTimeOffset.FromUnixTimeMilliseconds(l.Time), l.Latitude, l.Longitude,
            l.HasSpeed ? l.Speed * 3.6 : null, l.HasBearing ? l.Bearing : null, l.HasAccuracy ? l.Accuracy : null, SeaLevel(l)));
    }

    public void OnProviderDisabled(string provider) => Problem = "Location is switched off. Turn it on to go on recording.";
    public void OnProviderEnabled(string provider) => Problem = null;
    public void OnStatusChanged(string? provider, [GeneratedEnum] Availability status, Bundle? extras) { }

    private global::Android.Locations.Altitude.AltitudeConverter? _converter;

    /// <summary>
    /// GPS measures height above a smooth globe, which over India lies some 50 m above sea level. Newer Androids know the
    /// difference for every place; for older ones the usual difference is near enough for a hill road.
    /// </summary>
    private double? SeaLevel(Location l)
    {
        if (!l.HasAltitude) return null;
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            try
            {
                if (!l.HasMslAltitude) (_converter ??= new()).AddMslAltitudeToLocation(this, l);
                if (l.HasMslAltitude) return l.MslAltitudeMeters;
            }
            catch (Java.Lang.Exception) { /* as on older phones */ }
        }
        return l is { Latitude: > 6 and < 37, Longitude: > 68 and < 98 } ? l.Altitude + 50 : l.Altitude;
    }

    public override void OnDestroy()
    {
        IsRunning = false;
        ((LocationManager)GetSystemService(LocationService)!).RemoveUpdates(this);
        _thread?.QuitSafely();
        if (_awake is { IsHeld: true }) _awake.Release();
        base.OnDestroy();
    }

    private Notification BuildNotification()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var channel = new NotificationChannel(ChannelId, "Ride recording", NotificationImportance.Low) { Description = "Shown while the app records your ride" };
            channel.SetShowBadge(false);
            ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(channel);
        }

        var open = new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop).PutExtra(BbgMessagingService.LinkExtra, "/ride-log");
        var began = RideTapeFile.Read(0, 1) is [var first] ? first.At : DateTimeOffset.UtcNow;
        return new NotificationCompat.Builder(this, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_ride)!
            .SetContentTitle("Recording your ride")!
            .SetContentText("Tap to see it or finish")!
            .SetWhen(began.ToUnixTimeMilliseconds())!
            .SetUsesChronometer(true)!
            .SetOngoing(true)!
            .SetPriority(NotificationCompat.PriorityLow)!
            .SetCategory(NotificationCompat.CategoryService)!
            .SetForegroundServiceBehavior(NotificationCompat.ForegroundServiceImmediate)!
            .SetContentIntent(PendingIntent.GetActivity(this, NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable))!
            .Build()!;
    }
}
