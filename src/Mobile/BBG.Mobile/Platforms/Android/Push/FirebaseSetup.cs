using Android.App;
using Android.Content;
using Android.Media;
using Firebase;

namespace BBG.Mobile.Platforms.Android.Push;

/// <summary>
/// Starts Firebase from build-time settings (no google-services.json in the repository) and creates
/// the "sos" notification channel: loud, heads-up, visible on the lock screen.
/// </summary>
internal static class FirebaseSetup
{
    public const string SosChannelId = "sos";

    public static bool IsConfigured { get; private set; }

    public static void Initialize(Context context)
    {
        CreateSosChannel(context);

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

    private static void CreateSosChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        var channel = new NotificationChannel(SosChannelId, "SOS alerts", NotificationImportance.High)
        {
            Description = "A rider on your ride needs help.",
            LockscreenVisibility = NotificationVisibility.Public
        };
        channel.EnableVibration(true);
        channel.SetVibrationPattern([0, 500, 200, 500, 200, 900]);
        channel.EnableLights(true);
        channel.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Notification),
            new AudioAttributes.Builder().SetUsage(AudioUsageKind.NotificationEvent)!.SetContentType(AudioContentType.Sonification)!.Build());

        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        manager.CreateNotificationChannel(channel);
    }
}
