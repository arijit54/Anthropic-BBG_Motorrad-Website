using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <summary>
/// The device's GPS. Each host supplies its own: the website uses the browser's geolocation,
/// the app uses the phone's native location services (and its permission prompt).
/// </summary>
public interface ILocationSource
{
    /// <summary>Loads whatever reading the GPS needs while there is signal, so it works without.</summary>
    Task PrepareAsync() => Task.CompletedTask;

    /// <summary>Watching goes on with the phone locked or another app open.</summary>
    bool WorksWhenLocked => false;

    /// <summary>One fix for an SOS, or null when there is none in time. Never throws: an SOS goes out without a position rather than not at all.</summary>
    Task<GeoFix?> GetCurrentAsync(TimeSpan timeout);

    /// <summary>
    /// Streams fixes until the returned handle is disposed. Problems (permission denied, no GPS) are
    /// reported through <paramref name="onError"/>; watching may still recover and deliver fixes later.
    /// Implementations also keep the screen awake while watching, for a phone on the handlebar.
    /// </summary>
    Task<IAsyncDisposable> WatchAsync(Func<GeoFix, Task> onFix, Func<string, Task> onError);
}
