namespace BBG.Web.UI.Riding;

/// <summary>
/// The ride being recorded, for every page: it goes on while the rider looks at others, and is picked up again when the
/// app was closed in between.
/// </summary>
public sealed class RideRecorder(IRideTape tape, RideBook book, TimeProvider? time = null) : IAsyncDisposable
{
    public static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(2);
    /// <summary>An app closed for longer than this isn't the same ride any more, unless the rider says so.</summary>
    private static readonly TimeSpan SameRide = TimeSpan.FromMinutes(30);
    private const double ShortestKm = 0.5;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private RideMeter _meter = new();
    private CancellationTokenSource? _reading;
    private Guid _ride, _member;
    private int _read;

    public RideMeter Meter => _meter;
    public Guid RideId => _ride;
    /// <summary>The newest reading: where the rider is now.</summary>
    public RideFix? LastFix { get; private set; }
    public bool IsOn { get; private set; }
    /// <summary>A ride from earlier that was never finished; <see cref="IsOn"/> is false.</summary>
    public bool IsUnfinished { get; private set; }
    public string? Problem { get; private set; }
    public bool WorksInBackground => tape.WorksInBackground;

    public event Action? Changed;

    /// <summary>On opening the app: goes on with a ride that was being recorded.</summary>
    public async Task PickUpAsync(Guid memberId)
    {
        if (IsOn || (IsUnfinished && _member == memberId)) return;
        _member = memberId;
        if (await tape.GetAsync() is not { } state) return;
        if (state.MemberId != memberId) { await tape.ClearAsync(); return; }

        _ride = state.RideId;
        await ReadAsync(new RideMeter());
        if (!state.Running && _meter.LastAt is null) { await ForgetAsync(); return; } // closed before the first reading
        if (state.Running || _time.GetUtcNow() - (_meter.LastAt ?? DateTimeOffset.MinValue) < SameRide) await GoOnAsync();
        else { IsUnfinished = true; Changed?.Invoke(); }
    }

    public async Task StartAsync(Guid memberId)
    {
        if (IsOn) return;
        (_member, _ride, _meter, _read, LastFix) = (memberId, Guid.NewGuid(), new RideMeter(), 0, null);
        await GoOnAsync();
    }

    /// <summary>Records on, after a start or an interruption.</summary>
    public async Task GoOnAsync()
    {
        Problem = await tape.StartAsync(_ride, _member);
        (IsOn, IsUnfinished) = (Problem is null, Problem is not null && _read > 0);
        if (IsOn)
        {
            _reading?.Cancel();
            _reading = new CancellationTokenSource();
            _ = KeepReadingAsync(_reading.Token);
        }
        Changed?.Invoke();
    }

    /// <summary>The finished ride, or null when there was next to nothing to keep.</summary>
    public async Task<DayRide?> FinishAsync()
    {
        _reading?.Cancel();
        await tape.StopAsync();
        await ReadAsync(_meter);
        DayRide? ride = null;
        if (_meter.Km >= ShortestKm)
        {
            await book.OpenAsync(_member);
            ride = await book.AddAsync(_ride, _meter);
        }
        await ForgetAsync();
        return ride;
    }

    /// <summary>Throws the recording away. Also when signing out.</summary>
    public async Task ForgetAsync()
    {
        _reading?.Cancel();
        await tape.ClearAsync();
        (IsOn, IsUnfinished, Problem, _meter, _read, LastFix) = (false, false, null, new RideMeter(), 0, null);
        Changed?.Invoke();
    }

    private async Task KeepReadingAsync(CancellationToken stop)
    {
        try
        {
            using var timer = new PeriodicTimer(ReadEvery, _time);
            while (await timer.WaitForNextTickAsync(stop))
            {
                await ReadAsync(_meter, stop);
                if (stop.IsCancellationRequested) return;
                var state = await tape.GetAsync();
                // The phone ended the recording by itself: once more, now that the app is open.
                if (state is { Running: false, Problem: null }) state = state with { Problem = await tape.StartAsync(_ride, _member) };
                Problem = state?.Problem;
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException) { }
    }

    private readonly SemaphoreSlim _one = new(1);

    private async Task ReadAsync(RideMeter into, CancellationToken stop = default)
    {
        await _one.WaitAsync(stop);
        try
        {
            if (into != _meter) (_meter, _read) = (into, 0);
            while (await tape.ReadAsync(_read) is { Count: > 0 } fixes)
            {
                foreach (var fix in fixes) _meter.Add(fix);
                LastFix = fixes[^1];
                _read += fixes.Count;
            }
        }
        finally { _one.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        _reading?.Cancel();
        return ValueTask.CompletedTask;
    }
}
