using Android.App;
using Android.Content;
using Android.Content.PM;
using BBG.Web.UI.Apps;
using AndroidApp = Android.App.Application;

namespace BBG.Mobile.Platforms.Android.Updates;

/// <summary>
/// Installs a downloaded release over the running app with Android's PackageInstaller, the way app stores do:
/// the APK streams straight into an install session, and Android shows its own "Do you want to update this app?"
/// window. From Android 12 the app may ask to skip that window: Android allows it once the app installed the
/// version being replaced (so from the second in-app update on). Android checks that the new APK is signed with
/// the same key as the installed app, and closes the app to replace it; <see cref="AppUpdatedReceiver"/> then
/// posts an "Updated" notification that reopens it.
/// Needs REQUEST_INSTALL_PACKAGES, which only GitHub release builds declare (Platforms/Android/SelfUpdate.xml).
/// </summary>
internal static class ApkInstaller
{
    private static TaskCompletionSource<UpdateInstallResult>? _pending;

    public static bool Supported =>
        OperatingSystem.IsAndroidVersionAtLeast(26) && HasInstallPermission();

    public static async Task<UpdateInstallResult> InstallAsync(Stream apk, long? length, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return UpdateInstallResult.Failed("this Android version can't update in the app.");

        var context = AndroidApp.Context;
        var installer = context.PackageManager!.PackageInstaller;
        var parameters = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        parameters.SetAppPackageName(context.PackageName);
        parameters.SetInstallReason(PackageInstallReason.User);
        if (length is > 0) parameters.SetSize(length.Value);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) parameters.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);

        var sessionId = installer.CreateSession(parameters);
        using var session = installer.OpenSession(sessionId);
        try
        {
            using (var target = session.OpenWrite("BBG-Motorrad.apk", 0, length ?? -1))
            {
                var buffer = new byte[81920];
                long written = 0;
                int read;
                while ((read = await apk.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    written += read;
                    if (length is > 0) progress?.Report(Math.Min(0.99, (double)written / length.Value));
                }
                session.Fsync(target);
            }
            progress?.Report(1);

            var done = new TaskCompletionSource<UpdateInstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _pending, done)?.TrySetResult(UpdateInstallResult.Cancelled);

            // Android reports back (confirm needed, failed, cancelled) through this broadcast. It fills in extras, so mutable.
            var status = new Intent(context, typeof(InstallStatusReceiver));
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            var callback = PendingIntent.GetBroadcast(context, sessionId, status, flags)!;
            session.Commit(callback.IntentSender);
            return await done.Task.WaitAsync(cancellationToken);
        }
        catch
        {
            session.Abandon();
            throw;
        }
    }

    internal static void Report(UpdateInstallResult result) => Interlocked.Exchange(ref _pending, null)?.TrySetResult(result);

    private static bool HasInstallPermission()
    {
        var context = AndroidApp.Context;
        var info = OperatingSystem.IsAndroidVersionAtLeast(33)
            ? context.PackageManager!.GetPackageInfo(context.PackageName!, PackageManager.PackageInfoFlags.Of((long)PackageInfoFlags.Permissions))
#pragma warning disable CA1422 // the flags overload is the only one before Android 13
            : context.PackageManager!.GetPackageInfo(context.PackageName!, PackageInfoFlags.Permissions);
#pragma warning restore CA1422
        return info?.RequestedPermissions?.Contains(global::Android.Manifest.Permission.RequestInstallPackages) == true;
    }
}

/// <summary>Android's answers about an install session: confirm with the rider, or how it ended.</summary>
[BroadcastReceiver(Exported = false)]
internal sealed class InstallStatusReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        var status = (PackageInstallStatus)intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        switch (status)
        {
            case PackageInstallStatus.PendingUserAction:
                var confirm = OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? intent.GetParcelableExtra(Intent.ExtraIntent, Java.Lang.Class.FromType(typeof(Intent))) as Intent
#pragma warning disable CA1422
                    : intent.GetParcelableExtra(Intent.ExtraIntent) as Intent;
#pragma warning restore CA1422
                if (confirm is null) { ApkInstaller.Report(UpdateInstallResult.Failed("Android didn't open the install window.")); return; }
                confirm.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(confirm);
                break; // the rider's answer comes back as another status
            case PackageInstallStatus.Success:
                ApkInstaller.Report(UpdateInstallResult.Installing);
                break;
            case PackageInstallStatus.FailureAborted:
                ApkInstaller.Report(UpdateInstallResult.Cancelled);
                break;
            case PackageInstallStatus.FailureConflict:
            case PackageInstallStatus.FailureIncompatible:
                ApkInstaller.Report(UpdateInstallResult.Failed("this phone has a test version of the app. Uninstall it once, then install from the website's app page."));
                break;
            case PackageInstallStatus.FailureStorage:
                ApkInstaller.Report(UpdateInstallResult.Failed("there isn't enough free space on the phone."));
                break;
            default:
                var message = intent.GetStringExtra(PackageInstaller.ExtraStatusMessage);
                ApkInstaller.Report(UpdateInstallResult.Failed(string.IsNullOrWhiteSpace(message) ? "Android refused the update." : message));
                break;
        }
    }
}

/// <summary>
/// Android closes the app to replace it and doesn't reopen it. When the new version is in place this posts a quiet
/// "Updated · tap to open" notification, so the rider is one tap from where they were.
/// </summary>
[BroadcastReceiver(Exported = true)]
[IntentFilter([Intent.ActionMyPackageReplaced])]
internal sealed class AppUpdatedReceiver : BroadcastReceiver
{
    private const string ChannelId = "app-updates";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != Intent.ActionMyPackageReplaced) return;

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
            manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "App updates", NotificationImportance.Default)
            {
                Description = "Tells you when BBG Motorrad has been updated.",
            });
        }

        var open = new Intent(context, typeof(MainActivity)).SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var tap = PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var version = AppInfo.Current.VersionString;
        var notification = new AndroidX.Core.App.NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_sos)!
            .SetContentTitle("BBG Motorrad updated")!
            .SetContentText($"Version {version} is ready. Tap to open.")!
            .SetAutoCancel(true)!
            .SetContentIntent(tap)!
            .Build()!;
        try { AndroidX.Core.App.NotificationManagerCompat.From(context)?.Notify("app-updated", 2, notification); }
        catch (Java.Lang.SecurityException) { } // notifications not allowed: the rider opens the app from its icon
    }
}
