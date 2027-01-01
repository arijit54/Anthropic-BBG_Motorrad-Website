using System.Net;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.Riding;

/// <summary>What the rider chose when starting: where to, and whether others may see them on the way.</summary>
/// <param name="Road">The road there (encoded polyline), if it could be measured.</param>
public sealed record RidePlan(Guid RideId, bool Share, RouteStop? From = null, RouteStop? To = null, string? Road = null, double? Km = null, int? Minutes = null);

/// <summary>
/// Goes along with <see cref="RideRecorder"/>: keeps the ride's destination, and while the rider wants it sends where
/// they are to the club every few seconds. It uses the recorder's readings, so in the Android app it goes on with the
/// screen off. Sharing ends with the ride, and the club is told so until it has heard.
/// </summary>
public sealed class RideSharer : IDisposable
{
    public static readonly TimeSpan SendEvery = TimeSpan.FromSeconds(10), TryAgainEvery = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private const double VagueMetres = 200;
    private const string PlanKey = "bbg.riding.plan", SharedKey = "bbg.riding.shared";

    private sealed record Shared(Guid RideId);

    private readonly RideRecorder _recorder;
    private readonly IDeviceStore _store;
    private readonly IRidersOutApi _api;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _one = new(1);
    private readonly CancellationTokenSource _life = new();
    private DateTimeOffset _next;
    /// <summary>The club may be showing this rider: to be taken back once they no longer share.</summary>
    private bool _shown, _takingBack;

    public RideSharer(RideRecorder recorder, IDeviceStore store, IRidersOutApi api, TimeProvider? time = null)
    {
        (_recorder, _store, _api, _time) = (recorder, store, api, time ?? TimeProvider.System);
        _recorder.Changed += OnRecorder;
    }

    public RidePlan? Plan { get; private set; }
    public bool IsSharing => Plan is { Share: true } && _recorder.IsOn;
    public DateTimeOffset? LastSentAt { get; private set; }
    public string? Problem { get; private set; }

    public event Action? Changed;

    /// <summary>The ride has just begun.</summary>
    public async Task BeginAsync(RidePlan plan)
    {
        (LastSentAt, Problem, _next) = (null, null, default);
        await KeepAsync(plan with { RideId = _recorder.RideId });
    }

    /// <summary>After the recorder picked up a ride from before the app was closed.</summary>
    public async Task PickUpAsync()
    {
        if (Plan is not null) return;
        _shown |= await _store.GetAsync<Shared>(SharedKey) is not null;
        var plan = await _store.GetAsync<RidePlan>(PlanKey);
        if (Plan is not null) return; // one just begun goes first
        if (plan is not null && (_recorder.IsOn || _recorder.IsUnfinished) && plan.RideId == _recorder.RideId)
        {
            Plan = plan;
            Changed?.Invoke();
        }
        else if (plan is not null) await _store.RemoveAsync(PlanKey);
        if (!IsSharing) _ = TakeBackAsync();
    }

    public Task ChangeAsync(Func<RidePlan, RidePlan> change) => KeepAsync(change(Plan ?? new RidePlan(_recorder.RideId, false)));

    private async Task KeepAsync(RidePlan plan)
    {
        var stopped = Plan is { Share: true } && !plan.Share;
        Plan = plan;
        _next = default; // others see a new destination at once
        if (stopped) (LastSentAt, Problem) = (null, null);
        Changed?.Invoke();
        await _store.SetAsync(PlanKey, plan);
        if (stopped) _ = TakeBackAsync();
    }

    /// <summary>The ride is over, or the rider signs out: call it while still signed in. Waits for the club to hear, but not for long.</summary>
    public async Task EndAsync()
    {
        (Plan, LastSentAt, Problem) = (null, null, null);
        Changed?.Invoke();
        await _store.RemoveAsync(PlanKey);
        await Task.WhenAny(TakeBackAsync(), Task.Delay(TimeSpan.FromSeconds(8)));
    }

    private void OnRecorder()
    {
        if (Plan is null) return;
        if (_recorder is { IsOn: false, IsUnfinished: false, Problem: null }) { _ = EndAsync(); return; }
        if (IsSharing && _time.GetUtcNow() >= _next && _recorder.LastFix is { } fix && !(fix.Accuracy > VagueMetres))
        {
            _next = _time.GetUtcNow() + SendEvery;
            _ = SendAsync(fix);
        }
    }

    private async Task SendAsync(RideFix f)
    {
        if (!await _one.WaitAsync(0)) return; // the last one is still on its way; the next says more
        try
        {
            if (!IsSharing || Plan is not { } plan) return;
            if (!_shown)
            {
                _shown = true;
                await _store.SetAsync(SharedKey, new Shared(plan.RideId));
            }
            using var patience = new CancellationTokenSource(Patience);
            var answer = await _api.ShareAsync(plan.RideId, new GeoFix(f.Latitude, f.Longitude, null, f.Heading, f.Accuracy, f.At), plan.To, patience.Token);
            if (!IsSharing) return;
            if (answer.IsSuccess) (LastSentAt, Problem) = (_time.GetUtcNow(), null);
            else Problem = answer.Status == HttpStatusCode.Unauthorized ? "You're signed out, so others can't see you. Sign in again."
                : answer.Status == 0 ? "No signal. Others see where you last were." : answer.Error;
            Changed?.Invoke();
        }
        catch (Exception) { /* never in the way of the recording; the next one is due in seconds */ }
        finally { _one.Release(); }
    }

    /// <summary>Has the club forget this rider's position, trying again without signal. What fails for good it forgets by itself after an hour.</summary>
    private async Task TakeBackAsync()
    {
        if (!_shown || _takingBack) return;
        _takingBack = true;
        try
        {
            while (_shown && !IsSharing && !_life.IsCancellationRequested)
            {
                await _one.WaitAsync(_life.Token); // after a position that is still on its way
                try
                {
                    if (IsSharing) return;
                    using var patience = new CancellationTokenSource(Patience);
                    var answer = await _api.StopAsync(patience.Token);
                    if (answer.Status == HttpStatusCode.Unauthorized) return; // signed out: tried once more at the next start
                    if (answer.IsSuccess)
                    {
                        _shown = false;
                        await _store.RemoveAsync(SharedKey);
                        return;
                    }
                }
                finally { _one.Release(); }
                await Task.Delay(TryAgainEvery, _time, _life.Token);
            }
        }
        catch (Exception) { /* the app is closing */ }
        finally { _takingBack = false; }
    }

    public void Dispose()
    {
        _recorder.Changed -= OnRecorder;
        _life.Cancel();
    }
}
