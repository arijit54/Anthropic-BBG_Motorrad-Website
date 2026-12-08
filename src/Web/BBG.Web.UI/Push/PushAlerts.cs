using BBG.Web.UI.Api;

namespace BBG.Web.UI.Push;

public enum PushAlertState { Unavailable, Blocked, Off, On }

/// <summary>
/// SOS alerts on this device: opt in, opt out, keep the server's record current, and forget the
/// device on sign-out so the next person to sign in on a shared phone does not get the alerts.
/// </summary>
public sealed class PushAlerts(INotificationsApi api, IPushRegistrar registrar)
{
    public async Task<(PushAlertState State, string? Note)> GetStateAsync()
    {
        switch (await registrar.GetPermissionAsync())
        {
            case PushPermission.Unsupported:
                return (PushAlertState.Unavailable, "This browser can't receive alerts. On a phone, use the BBG MOTORRAD app.");
            case PushPermission.NeedsHomeScreen:
                return (PushAlertState.Unavailable, "On iPhone, SOS alerts need the BBG MOTORRAD app on your Home Screen: in Safari tap Share, then Add to Home Screen, and open it from there. See \"Get the app\" in the menu.");
            case PushPermission.NotConfigured:
                return (PushAlertState.Unavailable, "Alerts aren't set up in this build of the app.");
            case PushPermission.Denied:
                return (PushAlertState.Blocked, "Notifications are blocked for BBG MOTORRAD. Allow them in your device or browser settings, then turn alerts on here.");
        }

        return await registrar.GetCurrentAsync() is not null && await registrar.GetPermissionAsync() == PushPermission.Granted
            ? (PushAlertState.On, null)
            : (PushAlertState.Off, null);
    }

    /// <returns>Null on success, otherwise what went wrong, in words for the rider.</returns>
    public async Task<string?> EnableAsync()
    {
        var config = await api.GetPushConfigAsync();
        if (!config.IsSuccess) return config.Error;
        if (!config.Value!.Platforms.Contains(registrar.Platform)) return "SOS alerts aren't switched on for the club yet. Ask an admin.";

        var subscribed = await registrar.SubscribeAsync(config.Value.WebPushPublicKey);
        if (subscribed.Registration is null) return subscribed.Problem ?? "Alerts could not be turned on.";

        var saved = await api.RegisterPushDeviceAsync(subscribed.Registration);
        if (saved.IsSuccess) return null;

        await registrar.UnsubscribeAsync();
        return saved.Error;
    }

    public async Task DisableAsync()
    {
        if (await registrar.GetCurrentAsync() is { } current)
        {
            await api.UnregisterPushDeviceAsync(current.Token);
            await registrar.UnsubscribeAsync();
        }
    }

    /// <summary>On start-up: re-send this device's registration (tokens rotate; the server may have forgotten it).</summary>
    public async Task SyncAsync()
    {
        try
        {
            if (await registrar.GetPermissionAsync() == PushPermission.Granted && await registrar.GetCurrentAsync() is { } current)
            {
                await api.RegisterPushDeviceAsync(current);
            }
        }
        catch (Exception)
        {
            // Offline at start-up: the next start tries again.
        }
    }

    /// <summary>Before signing out, while the session can still call the server.</summary>
    public async Task ForgetDeviceAsync()
    {
        try { await DisableAsync(); }
        catch (Exception) { /* signing out must not fail because the network did */ }
    }

    public Task ListenForOpensAsync(Func<string, Task> open) => registrar.ListenForOpensAsync(open);
}
