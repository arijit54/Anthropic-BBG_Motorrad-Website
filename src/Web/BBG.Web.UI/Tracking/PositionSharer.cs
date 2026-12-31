using System.Net;
using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

public enum SharingState { Off, WaitingForGps, Sharing, Retrying, Stopped }

/// <summary>
/// Shares this rider's position while they choose to. GPS fixes arrive often; only the newest
/// one is kept and sent every few seconds, because the service keeps just the latest fix per rider.
/// A failed send is retried with whatever fix is newest by then, so coming back into coverage
/// moves the rider straight to where they are now.
/// </summary>
public sealed class PositionSharer(ITrackingApi tracking, ILocationSource location) : IAsyncDisposable
{
    public static readonly TimeSpan SendEvery = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private IAsyncDisposable? _watch;
    private CancellationTokenSource? _loop;
    /// <summary>A parked phone gets no new fixes; it still reports in, so nobody thinks it has gone silent.</summary>
    public static readonly TimeSpan ReportInEvery = TimeSpan.FromMinutes(2);

    private Guid _rideId;
    private GeoFix? _pending;

    public SharingState State { get; private set; } = SharingState.Off;
    public string? Problem { get; private set; }
    public DateTimeOffset? LastSentAt { get; private set; }
    public GeoFix? LastFix { get; private set; }

    /// <summary>Raised whenever <see cref="State"/>, <see cref="Problem"/> or <see cref="LastSentAt"/> changes.</summary>
    public event Func<Task>? Changed;

    public bool IsOn => State is not (SharingState.Off or SharingState.Stopped);

    public async Task StartAsync(Guid rideId)
    {
        if (IsOn) return;
        (_rideId, LastSentAt) = (rideId, null);
        (State, Problem, _pending) = (SharingState.WaitingForGps, null, null);
        await NotifyAsync();

        _loop = new CancellationTokenSource();
        _watch = await location.WatchAsync(OnFixAsync, OnLocationProblemAsync);
        _ = SendLoopAsync(rideId, _loop.Token);
    }

    public async Task StopAsync(SharingState state = SharingState.Off, string? problem = null)
    {
        var sharedUntilNow = IsOn && LastSentAt is not null;
        _loop?.Cancel();
        _loop = null;
        if (_watch is not null)
        {
            await _watch.DisposeAsync();
            _watch = null;
        }
        (State, Problem) = (state, problem);
        await NotifyAsync();
        if (sharedUntilNow && state == SharingState.Off) _ = SayStoppedAsync(_rideId);
    }

    private async Task SayStoppedAsync(Guid rideId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await tracking.StopSharingAsync(rideId, timeout.Token); }
        catch (Exception) { /* no signal: others see "last seen", which is true */ }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private Task OnFixAsync(GeoFix fix)
    {
        lock (_gate) { _pending = fix; }
        LastFix = fix;
        if (Problem is not null && State != SharingState.Retrying) Problem = null;
        return Task.CompletedTask;
    }

    private Task OnLocationProblemAsync(string message)
    {
        Problem = message;
        return NotifyAsync();
    }

    private async Task SendLoopAsync(Guid rideId, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var nextSend = DateTimeOffset.MinValue;
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                GeoFix? fix;
                lock (_gate) { fix = _pending; }
                if (fix is null && LastSentAt is { } sent && DateTimeOffset.UtcNow - sent > ReportInEvery) fix = LastFix;
                if (fix is null || DateTimeOffset.UtcNow < nextSend) continue;

                nextSend = DateTimeOffset.UtcNow + SendEvery;
                await SendAsync(rideId, fix, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task SendAsync(Guid rideId, GeoFix fix, CancellationToken ct)
    {
        ApiResult<PositionsAccepted> result;
        try
        {
            result = await tracking.ReportPositionsAsync(rideId, [fix], ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            result = new ApiResult<PositionsAccepted>(null, "No connection. Your position will be sent when you are back in coverage.", 0);
        }

        if (result.IsSuccess)
        {
            lock (_gate) { if (_pending == fix) _pending = null; }
            (State, Problem, LastSentAt) = (SharingState.Sharing, null, DateTimeOffset.UtcNow);
        }
        else if (result.Status is HttpStatusCode.Conflict or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            // Tracking ended, or this rider is no longer on the ride: retrying will not help.
            await StopAsync(SharingState.Stopped, result.Error);
            return;
        }
        else if (result.Status == HttpStatusCode.BadRequest)
        {
            // This fix was rejected (e.g. a wild GPS reading); drop it and wait for the next one.
            lock (_gate) { if (_pending == fix) _pending = null; }
            Problem = result.Error;
        }
        else
        {
            (State, Problem) = (SharingState.Retrying, result.Error);
        }
        await NotifyAsync();
    }

    private Task NotifyAsync() => Changed?.Invoke() ?? Task.CompletedTask;
}
