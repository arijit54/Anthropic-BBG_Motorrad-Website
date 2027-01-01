using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;
using BBG.Mobile.Platforms.Android;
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

    /// <summary>Status and navigation bars in the page's own colour, with icons that show on it, so pages run edge to edge.</summary>
    internal void PaintSystemBars()
    {
        if (Window is not { } window) return;
        var light = AndroidPhoneBars.Light;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            // From Android 15 apps draw behind transparent system bars, and these colours no longer apply.
            // Dark icons on the navigation bar need Android 8; before that it stays black.
            var page = global::Android.Graphics.Color.ParseColor(light ? "#F6F5F1" : "#0A0A0A");
            window.SetStatusBarColor(global::Android.Graphics.Color.ParseColor(light ? "#F4F0E6" : "#0A0A0A")); // the top bar's
            window.SetNavigationBarColor(OperatingSystem.IsAndroidVersionAtLeast(26) ? page : global::Android.Graphics.Color.ParseColor("#0A0A0A"));
        }

        if (WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
        {
            bars.AppearanceLightStatusBars = light;
            bars.AppearanceLightNavigationBars = light;
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        PushLinks.Publish(intent?.GetStringExtra(BbgMessagingService.LinkExtra));
    }
}
