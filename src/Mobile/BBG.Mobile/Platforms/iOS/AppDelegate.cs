using BBG.Mobile.Platforms.iOS.Push;
using Foundation;
using UIKit;
using UserNotifications;

namespace BBG.Mobile;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        // Set before launch finishes, so a tap on an alert that started the app still reaches the pages.
        UNUserNotificationCenter.Current.Delegate = AlertTaps.Instance;
        return base.FinishedLaunching(application, launchOptions);
    }

    // MauiUIApplicationDelegate is not a UIApplicationDelegate subclass, so these are bound to Apple's selectors directly.
    [Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
    public void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken) =>
        ApnsRegistration.Received(deviceToken);

    [Export("application:didFailToRegisterForRemoteNotificationsWithError:")]
    public void FailedToRegisterForRemoteNotifications(UIApplication application, NSError error) =>
        ApnsRegistration.Failed(error);
}
