using BBG.Web.UI.Api;
using BBG.Web.UI.Push;
#if ANDROID
using Android.Gms.Extensions;
using Firebase.Messaging;
using BBG.Mobile.Platforms.Android.Push;
#elif IOS
using BBG.Mobile.Platforms.iOS.Push;
using UserNotifications;
#endif

namespace BBG.Mobile.Services;

/// <summary>
/// <see cref="IPushRegistrar"/> for the app: Firebase Cloud Messaging on Android, Apple's push
/// service (APNs) directly on iPhone and iPad.
/// </summary>
internal sealed class MauiPushRegistrar : IPushRegistrar
{
    /// <summary>Remembers that the signed-in rider turned alerts on here (sign-out clears it).</summary>
    private const string EnabledKey = "bbg.push.enabled";

#if IOS
    public string Platform => "apns";
#else
    public string Platform => "fcm";
#endif

#if ANDROID
    public async Task<PushPermission> GetPermissionAsync()
    {
        if (!FirebaseSetup.IsConfigured) return PushPermission.NotConfigured;
        if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return PushPermission.Granted; // no runtime permission before Android 13

        return await MainThread.InvokeOnMainThreadAsync(() => Permissions.CheckStatusAsync<Permissions.PostNotifications>()) switch
        {
            PermissionStatus.Granted => PushPermission.Granted,
            PermissionStatus.Denied when !Permissions.ShouldShowRationale<Permissions.PostNotifications>() && Preferences.Default.Get("bbg.push.asked", false)
                => PushPermission.Denied,
            _ => PushPermission.Prompt
        };
    }

    public async Task<PushRegistration?> GetCurrentAsync()
    {
        if (!FirebaseSetup.IsConfigured || !Preferences.Default.Get(EnabledKey, false)) return null;
        var (token, _) = await TokenAsync();
        return token is null ? null : new PushRegistration(Platform, token, null, null);
    }

    public async Task<PushSubscribeResult> SubscribeAsync(string? webPushPublicKey)
    {
        if (!FirebaseSetup.IsConfigured) return new(null, "Alerts aren't set up in this build of the app.");

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            var status = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.PostNotifications>);
            Preferences.Default.Set("bbg.push.asked", true);
            if (status != PermissionStatus.Granted)
            {
                return new(null, "Alerts stay off until you allow notifications for BBG MOTORRAD in your phone's settings.");
            }
        }

        FirebaseMessaging.Instance.AutoInitEnabled = true;
        var (token, problem) = await TokenAsync();
        if (token is null) return new(null, $"Google's push service didn't accept this phone. Check your connection and try again. If it keeps happening, send the club this: {problem}");

        Preferences.Default.Set(EnabledKey, true);
        return new(new PushRegistration(Platform, token, null, null), null);
    }

    public async Task UnsubscribeAsync()
    {
        Preferences.Default.Set(EnabledKey, false);
        if (!FirebaseSetup.IsConfigured) return;
#pragma warning disable CS0618 // see TokenAsync
        try { await FirebaseMessaging.Instance.DeleteToken(); } catch (Exception) { /* offline: the token stays unused */ }
#pragma warning restore CS0618
    }

    // The binding marks GetToken/DeleteToken deprecated and binds no replacement; they are still how an FCM token is obtained.
    private static async Task<(string? Token, string? Problem)> TokenAsync()
    {
#pragma warning disable CS0618
        try
        {
            var token = (await FirebaseMessaging.Instance.GetToken().AsAsync<Java.Lang.String>())?.ToString();
            return string.IsNullOrEmpty(token) ? (null, "no token") : (token, null);
        }
        catch (Exception e)
        {
            // Google's own reason, e.g. "API key not valid" or SERVICE_NOT_AVAILABLE (no connection).
            var problem = e.GetBaseException().Message;
            return (null, problem.Length > 200 ? problem[..200] : problem);
        }
#pragma warning restore CS0618
    }
#elif IOS
    public async Task<PushPermission> GetPermissionAsync()
    {
        var settings = await UNUserNotificationCenter.Current.GetNotificationSettingsAsync();
        return settings.AuthorizationStatus switch
        {
            UNAuthorizationStatus.Authorized or UNAuthorizationStatus.Provisional or UNAuthorizationStatus.Ephemeral => PushPermission.Granted,
            UNAuthorizationStatus.Denied => PushPermission.Denied,
            _ => PushPermission.Prompt
        };
    }

    public async Task<PushRegistration?> GetCurrentAsync()
    {
        if (!Preferences.Default.Get(EnabledKey, false) || await GetPermissionAsync() != PushPermission.Granted) return null;
        // iOS hands out the same token again (or a new one after a restore), without asking the rider.
        try { return new PushRegistration(Platform, await ApnsRegistration.RequestTokenAsync(), null, null); }
        catch (Exception) { return null; }
    }

    public async Task<PushSubscribeResult> SubscribeAsync(string? webPushPublicKey)
    {
        var (granted, _) = await UNUserNotificationCenter.Current.RequestAuthorizationAsync(
            UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound | UNAuthorizationOptions.Badge);
        if (!granted)
        {
            return new(null, "Alerts stay off until you allow notifications for BBG MOTORRAD in Settings → Notifications.");
        }

        try
        {
            var token = await ApnsRegistration.RequestTokenAsync();
            Preferences.Default.Set(EnabledKey, true);
            return new(new PushRegistration(Platform, token, null, null), null);
        }
        catch (TimeoutException)
        {
            return new(null, "Couldn't reach Apple's push service. Check your connection and try again.");
        }
        catch (InvalidOperationException e)
        {
            // Typically a build signed without push ("no valid aps-environment entitlement"), or the simulator offline.
            return new(null, $"This iPhone couldn't sign up for alerts: {e.Message}");
        }
    }

    public Task UnsubscribeAsync()
    {
        // The server forgets the token; iOS keeps it, ready for the next time alerts are switched on.
        Preferences.Default.Set(EnabledKey, false);
        return Task.CompletedTask;
    }
#else
    public Task<PushPermission> GetPermissionAsync() => Task.FromResult(PushPermission.NotConfigured);
    public Task<PushRegistration?> GetCurrentAsync() => Task.FromResult<PushRegistration?>(null);
    public Task<PushSubscribeResult> SubscribeAsync(string? webPushPublicKey) => Task.FromResult(new PushSubscribeResult(null, "Alerts aren't available on this platform yet."));
    public Task UnsubscribeAsync() => Task.CompletedTask;
#endif

    public Task ListenForOpensAsync(Func<string, Task> open)
    {
        PushLinks.Listen(open);
        return Task.CompletedTask;
    }
}
