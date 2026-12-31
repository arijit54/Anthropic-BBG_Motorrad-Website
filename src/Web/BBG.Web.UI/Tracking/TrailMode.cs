using BBG.Web.UI.Api;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Tracking;

/// <summary>The rider's warning sound (wwwroot/js/trail.js).</summary>
public interface ITrailSignal
{
    /// <summary>Called right after a tap, because browsers allow sound only then.</summary>
    Task PrepareAsync();
    Task SoundAsync(bool offRoute);
}

/// <summary>
/// Riding by the phone alone: where the rider is on the route, a warning when they leave it, and a recording of
/// their track to find the way back. Needs GPS but no signal, and no live tracking.
/// </summary>
public sealed class TrailMode(ILocationSource location, TrackRecorder recorder, ITrailSignal signal) : IAsyncDisposable
{
    /// <summary>One stray fix is not a wrong turn.</summary>
    public const int FixesToBelieve = 3;
    public static readonly TimeSpan RemindEvery = TimeSpan.FromMinutes(1);
    private const int Reminders = 3;

    private IAsyncDisposable? _watch;
    private TrailGuide? _route, _guide;
    private Guid _member;
    private int _off, _reminded, _loads;
    private DateTimeOffset _warnedAt;

    public bool IsOn { get; private set; }
    public bool GoingBack { get; private set; }
    /// <summary>The rider left the line and was told; stays until they are back on it.</summary>
    public bool OffRoute { get; private set; }
    public string? Problem { get; private set; }
    public GeoFix? LastFix { get; private set; }
    public TrailPlace? Place { get; private set; }
    public TrackRecorder Track => recorder;
    /// <summary>Changes when the track must be drawn anew instead of growing.</summary>
    public int TrackVersion => _loads + recorder.Restarts;
    public bool HasRoute => _route is not null;

    /// <summary>Fuel and help along the ride.</summary>
    public RoadHelp Help { get; private set; } = new([], null);
    /// <summary>Where they are on the ride's road, km from its start; null off it and on the way back.</summary>
    public double? KmFromStart => GoingBack ? null : Place?.KmFromStart;
    private FuelGap? _toldToFill;

    public event Func<Task>? Changed;

    public async Task LoadAsync(Guid rideId, Guid memberId)
    {
        _member = memberId;
        await recorder.LoadAsync(rideId, memberId);
        _loads++;
    }

    public void SetRoute(string? geometry, IReadOnlyList<RouteStop>? stops)
    {
        _route = TrailGuide.ForRoute(geometry, stops);
        if (!GoingBack) Follow(_route);
        SetPlaces(Help.Places);
    }

    public void SetPlaces(IReadOnlyList<RoadPlace> places) => Help = new RoadHelp(places, _route?.LengthKm);

    public async Task StartAsync()
    {
        if (IsOn) return;
        (IsOn, Problem) = (true, null);
        await signal.PrepareAsync();
        await recorder.StartAsync(_member);
        await NotifyAsync();
        var watch = await location.WatchAsync(OnFixAsync, OnProblemAsync);
        if (IsOn) _watch = watch;
        else await watch.DisposeAsync();
    }

    public async Task StopAsync()
    {
        await PauseAsync();
        if (GoingBack) FollowRoute();
        await recorder.StopAsync();
        (LastFix, Place) = (null, null);
        await NotifyAsync();
    }

    /// <summary>Guides back along the rider's own track, as recorded until now.</summary>
    public void GoBack()
    {
        if (TrailGuide.BackAlong(recorder.Points) is not { } back) return;
        GoingBack = true;
        Follow(back);
    }

    public void FollowRoute()
    {
        GoingBack = false;
        Follow(_route);
    }

    public async Task DeleteTrackAsync()
    {
        await recorder.DeleteAsync();
        _loads++;
        await NotifyAsync();
    }

    private void Follow(TrailGuide? guide)
    {
        (_guide, _off, OffRoute) = (guide, 0, false);
        Place = LastFix is { } fix ? guide?.Locate(fix) : null;
    }

    private async Task OnFixAsync(GeoFix fix)
    {
        if (!IsOn) return;
        (LastFix, Problem) = (fix, null);
        await recorder.AddAsync(fix);
        Place = _guide?.Locate(fix);
        await WarnAsync(fix);
        if (Help.FillUpFor(KmFromStart) is { } gap && gap.FromKm != _toldToFill?.FromKm)
        {
            _toldToFill = gap;
            await signal.SoundAsync(offRoute: false); // the friendly one
        }
        await NotifyAsync();
    }

    private async Task WarnAsync(GeoFix fix)
    {
        if (Place is not { Joined: true } place || fix.AccuracyMetres > 100) return;
        if (place.OnRoute)
        {
            _off = 0;
            if (!OffRoute) return;
            OffRoute = false;
            await signal.SoundAsync(offRoute: false);
        }
        else if (OffRoute)
        {
            // Said a few times, then left alone: they may have meant to.
            if (_reminded >= Reminders || DateTimeOffset.UtcNow - _warnedAt < RemindEvery) return;
            _reminded++;
            _warnedAt = DateTimeOffset.UtcNow;
            await signal.SoundAsync(offRoute: true);
        }
        else if (++_off >= FixesToBelieve)
        {
            (OffRoute, _reminded, _warnedAt) = (true, 1, DateTimeOffset.UtcNow);
            await signal.SoundAsync(offRoute: true);
        }
    }

    private Task OnProblemAsync(string message)
    {
        Problem = message;
        return NotifyAsync();
    }

    private async Task PauseAsync()
    {
        IsOn = false;
        if (_watch is { } watch)
        {
            _watch = null;
            await watch.DisposeAsync();
        }
    }

    /// <summary>Leaving the page: the GPS stops, but the recording stays open and goes on when the page is opened again.</summary>
    public async ValueTask DisposeAsync()
    {
        var wasOn = IsOn;
        await PauseAsync();
        if (wasOn) await recorder.SaveAsync();
    }

    private Task NotifyAsync() => Changed?.Invoke() ?? Task.CompletedTask;
}

internal sealed class BrowserTrailSignal(IJSRuntime js) : ITrailSignal
{
    private IJSObjectReference? _module;

    public Task PrepareAsync() => CallAsync("prepare");
    public Task SoundAsync(bool offRoute) => CallAsync("signal", offRoute);

    private async Task CallAsync(string name, params object?[] args)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/trail.js");
            await _module.InvokeVoidAsync(name, args);
        }
        catch (JSException) { /* the page still says it */ }
    }
}
