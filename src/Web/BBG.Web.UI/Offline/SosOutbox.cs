using System.Net;
using BBG.Web.UI.Api;
using BBG.Web.UI.Auth;
using BBG.Web.UI.Tracking;
using Microsoft.AspNetCore.Components.Authorization;

namespace BBG.Web.UI.Offline;

/// <summary>An SOS this phone has not been able to hand over yet. The id is the alert's own, so sending it twice raises one alert.</summary>
public sealed record WaitingSos(
    Guid Id, Guid RideId, string RideTitle, Guid MemberId, string? Message, DateTimeOffset PressedAt,
    double? Latitude = null, double? Longitude = null, bool Attempted = false, string? Refused = null)
{
    public bool HasLocation => Latitude is not null && Longitude is not null;
}

/// <summary>"I'm on my way" or "I'm safe", pressed without signal.</summary>
public sealed record WaitingReply(Guid AlertId, Guid MemberId, bool Resolves, DateTimeOffset PressedAt);

/// <summary>
/// Sends SOS from places without signal. It is saved on the phone first, then sent again and again until the club has
/// it, also after the app was closed and opened. Nothing here ever claims it was sent before the server said so.
/// </summary>
public sealed class SosOutbox(ITrackingApi tracking, ILocationSource location, IDeviceStore store, AuthenticationStateProvider auth, SessionKeeper session) : IAsyncDisposable
{
    public const string Key = "bbg.sos.waiting";
    /// <summary>After this long the rider is asked first: a phone found in a drawer must not ring the whole club.</summary>
    public static readonly TimeSpan AskAfter = TimeSpan.FromHours(24);
    /// <summary>"On my way" says little after this long.</summary>
    private static readonly TimeSpan AcknowledgeWithin = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(30);

    private sealed record Saved(WaitingSos? Sos, List<WaitingReply> Replies);

    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly CancellationTokenSource _life = new();
    private List<WaitingReply> _replies = [];
    private Task? _loading, _loop;
    private IAsyncDisposable? _watch;
    private bool _watching;

    public WaitingSos? Waiting { get; private set; }
    /// <summary>At least one try has failed since it was pressed (or the app was opened).</summary>
    public bool HasFailed { get; private set; }
    public bool NeedsSignIn { get; private set; }
    /// <summary>The SOS that was handed over in this visit, until the rider closes the message.</summary>
    public SosAlert? LastSent { get; private set; }

    public bool MustAsk => Waiting is { } w && DateTimeOffset.UtcNow - w.PressedAt > AskAfter;
    public bool HasWaitingReply(Guid alertId) => _replies.Any(r => r.AlertId == alertId);

    public event Func<Task>? Changed;
    /// <summary>An SOS or a reply reached the club: the alert as it is now.</summary>
    public event Func<SosAlert, Task>? Delivered;

    /// <summary>Picks up what an earlier visit could not send.</summary>
    public Task LoadAsync() => _loading ??= LoadCoreAsync();

    public async Task RaiseAsync(Guid rideId, string rideTitle, Guid memberId, GeoFix? fix, string? message)
    {
        await LoadAsync();
        LastSent = null;
        // Pressed again while the first is still waiting: the same emergency, with the latest place and words.
        var again = Waiting is { Refused: null } w && w.RideId == rideId && w.MemberId == memberId && !MustAsk ? w : null;
        var sos = again is null
            ? new WaitingSos(Guid.NewGuid(), rideId, rideTitle, memberId, message, DateTimeOffset.UtcNow)
            : again with { Message = message ?? again.Message };
        Waiting = Placed(sos, fix);
        HasFailed = again is not null && HasFailed;
        // Saved before anything that can take time or fail.
        await SaveAsync();
        await NotifyAsync();

        if (fix is null && await FixAsync() is { } found && Waiting?.Id == sos.Id)
        {
            Waiting = Placed(Waiting, found);
            await SaveAsync();
            await NotifyAsync();
        }
        await SendAsync();
        Run();
    }

    /// <summary>The rider is safe before it was sent. If a try may have got through, the club is told it is over.</summary>
    public async Task WithdrawAsync()
    {
        if (Waiting is not { } sos) return;
        Waiting = null;
        if (sos.Attempted && sos.Refused is null) _replies.Add(new WaitingReply(sos.Id, sos.MemberId, Resolves: true, DateTimeOffset.UtcNow));
        await SaveAsync();
        await StopWatchingAsync();
        await NotifyAsync();
        Run();
    }

    /// <summary>An old SOS the rider says is still needed.</summary>
    public async Task SendNowAsync()
    {
        if (Waiting is null) return;
        Waiting = Waiting with { PressedAt = DateTimeOffset.UtcNow, Refused = null };
        await SaveAsync();
        await SendAsync();
        Run();
    }

    /// <summary>Sends "on my way" / "I'm safe", or keeps it for when there is signal. A refusal comes back to be shown.</summary>
    public async Task<ApiResult<SosAlert>> ReplyAsync(Guid alertId, Guid memberId, bool resolves)
    {
        await LoadAsync();
        var result = await SendReplyAsync(alertId, resolves);
        if (IsTemporary(result.Status))
        {
            _replies.RemoveAll(r => r.AlertId == alertId);
            _replies.Add(new WaitingReply(alertId, memberId, resolves, DateTimeOffset.UtcNow));
            await SaveAsync();
            await NotifyAsync();
            Run();
        }
        return result;
    }

    public Task DismissSentAsync()
    {
        LastSent = null;
        return NotifyAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _life.CancelAsync();
        await StopWatchingAsync();
    }

    /// <summary>One try for everything that waits. Public for tests; normally the loop calls it.</summary>
    public async Task SendAsync()
    {
        await _sending.WaitAsync();
        try
        {
            if (Waiting is null && _replies.Count == 0) return;
            await session.KeepAsync(_life.Token);
            var me = await SignedInAsAsync();
            await SendSosAsync(me);
            await SendRepliesAsync(me);
        }
        finally { _sending.Release(); }
        if (Waiting is null) await StopWatchingAsync();
        await NotifyAsync();
    }

    private async Task SendSosAsync(Guid? me)
    {
        if (Waiting is not { Refused: null } sos || MustAsk) return;
        NeedsSignIn = me != sos.MemberId;
        if (NeedsSignIn) { HasFailed = true; return; }

        if (!sos.Attempted)
        {
            Waiting = sos = sos with { Attempted = true };
            await SaveAsync();
        }
        var result = await TryAsync(ct => tracking.RaiseSosAsync(sos.RideId, sos, ct));

        if (result.IsSuccess)
        {
            if (Waiting?.Id == sos.Id)
            {
                (Waiting, LastSent, HasFailed) = (null, result.Value, false);
            }
            else
            {
                // Withdrawn while it was on its way: close the alert it became.
                _replies.RemoveAll(r => r.AlertId == sos.Id);
                _replies.Add(new WaitingReply(result.Value!.Id, sos.MemberId, Resolves: true, DateTimeOffset.UtcNow));
            }
            await SaveAsync();
            await DeliveredAsync(result.Value!);
        }
        else
        {
            HasFailed = true;
            if (result.Status == HttpStatusCode.Unauthorized) NeedsSignIn = true;
            // A conflict is two tries that crossed: the next one finds the alert.
            else if (!IsTemporary(result.Status) && result.Status != HttpStatusCode.Conflict && Waiting?.Id == sos.Id)
            {
                Waiting = Waiting with { Refused = result.Error };
                await SaveAsync();
            }
        }
    }

    private async Task SendRepliesAsync(Guid? me)
    {
        foreach (var reply in _replies.ToList())
        {
            if (DateTimeOffset.UtcNow - reply.PressedAt > (reply.Resolves ? AskAfter : AcknowledgeWithin))
            {
                _replies.Remove(reply);
                continue;
            }
            if (me != reply.MemberId) continue;
            var result = await SendReplyAsync(reply.AlertId, reply.Resolves);
            if (IsTemporary(result.Status) || result.Status == HttpStatusCode.Unauthorized) continue;
            _replies.Remove(reply); // done, or refused for good (such as an alert that is gone)
        }
        await SaveAsync();
    }

    private async Task<ApiResult<SosAlert>> SendReplyAsync(Guid alertId, bool resolves)
    {
        var result = await TryAsync(ct => resolves ? tracking.ResolveSosAsync(alertId, ct) : tracking.AcknowledgeSosAsync(alertId, ct));
        if (result.IsSuccess) await DeliveredAsync(result.Value!);
        return result;
    }

    private async Task<ApiResult<SosAlert>> TryAsync(Func<CancellationToken, Task<ApiResult<SosAlert>>> call)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        timeout.CancelAfter(AttemptTimeout);
        try { return await call(timeout.Token); }
        catch (Exception) { return new ApiResult<SosAlert>(null, "No connection.", 0); }
    }

    /// <summary>No answer, or a server that is waking up or struggling: worth another go.</summary>
    internal static bool IsTemporary(HttpStatusCode status) =>
        (int)status is 0 or >= 500 || status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests;

    private void Run()
    {
        if (_loop is null or { IsCompleted: true } && !_life.IsCancellationRequested && HasWork) _loop = LoopAsync();
    }

    private bool HasWork => Waiting is { Refused: null } && !MustAsk || _replies.Count > 0;

    private async Task LoopAsync()
    {
        try
        {
            for (var tries = 0; HasWork; tries++)
            {
                if (Waiting is not null) await WatchAsync();
                await Task.Delay(TimeSpan.FromSeconds(tries < 24 ? 5 : 15), _life.Token);
                await SendAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>While an SOS waits: the screen stays on (a sleeping phone sends nothing), and a missing position is filled in.</summary>
    private async Task WatchAsync()
    {
        if (_watching) return;
        _watching = true;
        try
        {
            var watch = await location.WatchAsync(async fix =>
            {
                if (Waiting is not { HasLocation: false } sos) return;
                Waiting = Placed(sos, fix);
                await SaveAsync();
                await NotifyAsync();
            }, _ => Task.CompletedTask);
            if (_watching) _watch = watch;
            else await watch.DisposeAsync();
        }
        catch (Exception) { _watching = false; }
    }

    private async Task StopWatchingAsync()
    {
        _watching = false;
        var watch = _watch;
        _watch = null;
        if (watch is null) return;
        try { await watch.DisposeAsync(); } catch (Exception) { }
    }

    private async Task<GeoFix?> FixAsync()
    {
        try { return await location.GetCurrentAsync(TimeSpan.FromSeconds(6)); }
        catch (Exception) { return null; }
    }

    private static WaitingSos Placed(WaitingSos sos, GeoFix? fix) =>
        fix is null ? sos : sos with { Latitude = fix.Latitude, Longitude = fix.Longitude };

    private async Task<Guid?> SignedInAsAsync() =>
        Guid.TryParse((await auth.GetAuthenticationStateAsync()).User.FindFirst("sub")?.Value, out var id) ? id : null;

    private async Task LoadCoreAsync()
    {
        if (await store.GetAsync<Saved>(Key) is not { } saved) return;
        (Waiting, _replies) = (saved.Sos, saved.Replies ?? []);
        HasFailed = Waiting is not null;
        await NotifyAsync();
        if (HasWork) _ = ResumeAsync();
    }

    private async Task ResumeAsync()
    {
        await SendAsync();
        Run();
    }

    private Task SaveAsync() => Waiting is null && _replies.Count == 0
        ? store.RemoveAsync(Key)
        : store.SetAsync(Key, new Saved(Waiting, _replies));

    private Task NotifyAsync() => Changed is { } changed ? Task.WhenAll(changed.GetInvocationList().Cast<Func<Task>>().Select(h => h())) : Task.CompletedTask;
    private Task DeliveredAsync(SosAlert alert) => Delivered is { } d ? Task.WhenAll(d.GetInvocationList().Cast<Func<SosAlert, Task>>().Select(h => h(alert))) : Task.CompletedTask;
}
