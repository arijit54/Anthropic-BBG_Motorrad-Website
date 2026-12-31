using Android.App;
using Android.Content;
using Android.Media;
using Firebase;

namespace BBG.Mobile.Platforms.Android.Push;

/// <summary>
/// Starts Firebase from build-time settings (no google-services.json in the repository) and creates
/// the notification channels: "sos-alarm" rings like an alarm clock (also on silent, at alarm volume) for an
/// unanswered SOS, "sos" makes one normal sound for its follow-ups. Android fixes a channel's sound when it is first created.
/// </summary>
internal static class FirebaseSetup
{
    public const string SosChannelId = "sos";
    public const string SosAlarmChannelId = "sos-alarm";
    public const string UpdatesChannelId = "app-new-version";
    public const string BikeChannelId = "bike-reminders";

    public static bool IsConfigured { get; private set; }

    public static void Initialize(Context context)
    {
        CreateChannels(context);

        var projectId = MauiProgram.BuildSetting("FirebaseProjectId");
        var appId = MauiProgram.BuildSetting("FirebaseAppId");
        var apiKey = MauiProgram.BuildSetting("FirebaseApiKey");
        var senderId = MauiProgram.BuildSetting("FirebaseSenderId");
        if (projectId is null || appId is null || apiKey is null || senderId is null) return;

        if (FirebaseApp.GetApps(context).Count == 0)
        {
            FirebaseApp.InitializeApp(context, new FirebaseOptions.Builder()
                .SetProjectId(projectId)
                .SetApplicationId(appId)
                .SetApiKey(apiKey)
                .SetGcmSenderId(senderId)
                .Build());
        }
        IsConfigured = true;
    }

    /// <summary>Two seconds long including a pause, so looping it sounds every 2 seconds.</summary>
    internal static global::Android.Net.Uri AlarmSound(Context context) =>
        global::Android.Net.Uri.Parse($"android.resource://{context.PackageName}/{Resource.Raw.sos_alarm}")!;

    private static void CreateChannels(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        var channel = new NotificationChannel(SosChannelId, "SOS updates", NotificationImportance.High)
        {
            Description = "Someone is responding to an SOS, or it was closed.",
            LockscreenVisibility = NotificationVisibility.Public
        };
        channel.EnableVibration(true);
        channel.SetVibrationPattern([0, 500, 200, 500, 200, 900]);
        channel.EnableLights(true);
        channel.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Notification),
            new AudioAttributes.Builder().SetUsage(AudioUsageKind.NotificationEvent)!.SetContentType(AudioContentType.Sonification)!.Build());

        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        manager.CreateNotificationChannel(channel);

        var alarm = new NotificationChannel(SosAlarmChannelId, "SOS alarm", NotificationImportance.High)
        {
            Description = "A rider on your ride needs help. Rings until someone responds.",
            LockscreenVisibility = NotificationVisibility.Public
        };
        alarm.EnableVibration(true);
        alarm.SetVibrationPattern([0, 500, 200, 500, 800]);
        alarm.EnableLights(true);
        alarm.SetSound(AlarmSound(context),
            new AudioAttributes.Builder().SetUsage(AudioUsageKind.Alarm)!.SetContentType(AudioContentType.Sonification)!.Build());
        manager.CreateNotificationChannel(alarm);

        // Its own channel, so riders can silence it without touching the SOS ones.
        manager.CreateNotificationChannel(new NotificationChannel(UpdatesChannelId, "New app version", NotificationImportance.High)
        {
            Description = "A new version of BBG Motorrad is ready to install."
        });
        manager.CreateNotificationChannel(new NotificationChannel(BikeChannelId, "Bike reminders", NotificationImportance.Default)
        {
            Description = "Service, insurance and PUC reminders from your garage."
        });
    }
}
