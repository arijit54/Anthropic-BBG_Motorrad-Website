using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;

namespace BBG.Mobile.Services;

/// <summary>
/// <see cref="ILocationSource"/> over the phone's own location services. Inside the app the web view
/// has no geolocation of its own, so the live map gets its fixes from here. The app keeps
/// the screen on while sharing, for the handlebar; on Android it also goes on when the rider locks the phone.
/// </summary>
internal sealed class MauiLocationSource : ILocationSource
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>Sharing a position and a waiting SOS can listen at once: the GPS runs from the first until the last. Main thread only.</summary>
    private static int _watching;

#if ANDROID
    public bool WorksWhenLocked => !Platforms.Android.Tracking.LiveLocationService.Refused;
#endif

    public async Task<GeoFix?> GetCurrentAsync(TimeSpan timeout)
    {
        try
        {
            if (!await EnsurePermissionAsync()) return null;
            var location = await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Best, timeout))
                           ?? await Geolocation.Default.GetLastKnownLocationAsync();
            return location is null ? null : ToFix(location);
        }
        catch (Exception)
        {
            return null; // feature off, not supported, or timed out: the SOS goes without a position
        }
    }

    public async Task<IAsyncDisposable> WatchAsync(Func<GeoFix, Task> onFix, Func<string, Task> onError)
    {
        if (!await EnsurePermissionAsync())
        {
            await onError("Location permission was denied. Allow it for BBG Motorrad in your phone's settings to share your position.");
            return Nothing.Instance;
        }

        void OnChanged(object? sender, GeolocationLocationChangedEventArgs e) => _ = onFix(ToFix(e.Location));
        void OnFailed(object? sender, GeolocationListeningFailedEventArgs e) =>
            _ = onError(e.Error == GeolocationError.Unauthorized
                ? "Location permission was withdrawn."
                : "Your position is unavailable right now. Check that location is switched on.");

        Geolocation.Default.LocationChanged += OnChanged;
        Geolocation.Default.ListeningFailed += OnFailed;
        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                _watching++;
                DeviceDisplay.Current.KeepScreenOn = true;
#if ANDROID
                Platforms.Android.Tracking.LiveLocationService.Start(Android.App.Application.Context);
#endif
                if (!Geolocation.Default.IsListeningForeground)
                    await Geolocation.Default.StartListeningForegroundAsync(new GeolocationListeningRequest(GeolocationAccuracy.Best, Interval));
            });
        }
        catch (Exception)
        {
            await onError("This phone cannot share its location right now. Check that location is switched on.");
        }

        return new Watch(OnChanged, OnFailed);
    }

    private static GeoFix ToFix(Location l) => new(
        l.Latitude, l.Longitude,
        l.Speed is { } metresPerSecond ? Math.Clamp(metresPerSecond * 3.6, 0, 400) : null,
        l.Course is { } course ? course % 360 : null,
        l.Accuracy,
        l.Timestamp);

    private static Task<bool> EnsurePermissionAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted) status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        return status == PermissionStatus.Granted;
    });

    private sealed class Watch(
        EventHandler<GeolocationLocationChangedEventArgs> onChanged,
        EventHandler<GeolocationListeningFailedEventArgs> onFailed) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Geolocation.Default.LocationChanged -= onChanged;
            Geolocation.Default.ListeningFailed -= onFailed;
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                _watching = Math.Max(0, _watching - 1);
                if (_watching > 0) return;
                Geolocation.Default.StopListeningForeground();
                DeviceDisplay.Current.KeepScreenOn = false;
#if ANDROID
                Platforms.Android.Tracking.LiveLocationService.Stop(Android.App.Application.Context);
#endif
            });
        }
    }

    private sealed class Nothing : IAsyncDisposable
    {
        public static readonly Nothing Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
