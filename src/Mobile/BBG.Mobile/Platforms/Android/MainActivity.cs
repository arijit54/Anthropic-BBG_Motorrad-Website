using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;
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
        PaintSystemBars();
        if (savedInstanceState is null) PushLinks.Publish(Intent?.GetStringExtra(BbgMessagingService.LinkExtra));
    }

    /// <summary>Black status and navigation bars with light icons, so the app's black pages run edge to edge.</summary>
    private void PaintSystemBars()
    {
        if (Window is not { } window) return;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            // From Android 15 apps draw behind transparent system bars, and these colours no longer apply.
            var black = Android.Graphics.Color.ParseColor("#0A0A0A");
            window.SetStatusBarColor(black);
            window.SetNavigationBarColor(black);
        }

        if (WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
        {
            bars.AppearanceLightStatusBars = false;
            bars.AppearanceLightNavigationBars = false;
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        PushLinks.Publish(intent?.GetStringExtra(BbgMessagingService.LinkExtra));
    }
}
