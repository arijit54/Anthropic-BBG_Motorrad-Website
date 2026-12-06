using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using BBG.Mobile.Platforms.Android.Push;
using BBG.Mobile.Services;

namespace BBG.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    // A tapped notification starts (or returns to) this activity with the path to open in its extras:
    // set by BbgMessagingService, or by Firebase from the message's data when the app was in the background.
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null) PushLinks.Publish(Intent?.GetStringExtra(BbgMessagingService.LinkExtra));
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        PushLinks.Publish(intent?.GetStringExtra(BbgMessagingService.LinkExtra));
    }
}
