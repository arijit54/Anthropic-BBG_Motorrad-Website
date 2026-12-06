using BBG.Web.UI.Api;
using BBG.Web.UI.Auth;
using Microsoft.AspNetCore.SignalR.Client;

namespace BBG.Web.UI.Tracking;

public enum LiveConnectionState { Connecting, Connected, Reconnecting, Offline }

/// <summary>Where the Tracking hub is: on the gateway, like every other call.</summary>
public sealed record TrackingHubAddress(Uri Url);

/// <summary>
/// The live map's SignalR connection. It only listens: everything a rider does goes over REST.
/// After every reconnect it joins the ride again, because the server forgets groups when a
/// connection drops, and hands the fresh snapshot to the page.
/// </summary>
public sealed class LiveRideConnection(TrackingHubAddress address, ITokenStore tokens) : IAsyncDisposable
{
    private HubConnection? _hub;
    private Guid _rideId;

    public event Func<LiveRide, Task>? Snapshot;
    public event Func<LiveSession, Task>? SessionChanged;
    public event Func<IReadOnlyList<LiveRider>, Task>? PositionsChanged;
    public event Func<SosAlert, Task>? SosChanged;
    public event Func<LiveConnectionState, Task>? StateChanged;

    public LiveConnectionState State { get; private set; } = LiveConnectionState.Offline;

    /// <summary>Connects and joins the ride. On failure the page keeps working from REST and can call this again.</summary>
    public async Task ConnectAsync(Guid rideId, CancellationToken cancellationToken = default)
    {
        _rideId = rideId;
        _hub ??= Build();
        if (_hub.State != HubConnectionState.Disconnected) return;

        await SetStateAsync(LiveConnectionState.Connecting);
        try
        {
            await _hub.StartAsync(cancellationToken);
            await JoinAsync();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            await SetStateAsync(LiveConnectionState.Offline);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_hub is not null) await _hub.DisposeAsync();
    }

    private HubConnection Build()
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(address.Url, o => o.AccessTokenProvider = async () => await tokens.GetAsync())
            .WithAutomaticReconnect(new KeepTrying())
            .Build();

        hub.On<LiveSession>("SessionChanged", s => Raise(SessionChanged, s));
        hub.On<Guid, List<LiveRider>>("PositionsChanged", (rideId, p) => rideId == _rideId ? Raise(PositionsChanged, p) : Task.CompletedTask);
        hub.On<SosAlert>("SosChanged", a => Raise(SosChanged, a));
        hub.Reconnecting += _ => SetStateAsync(LiveConnectionState.Reconnecting);
        hub.Reconnected += _ => JoinAsync();
        hub.Closed += _ => SetStateAsync(LiveConnectionState.Offline);
        return hub;
    }

    private async Task JoinAsync()
    {
        try
        {
            var snapshot = await _hub!.InvokeAsync<LiveRide>("JoinRide", _rideId);
            await SetStateAsync(LiveConnectionState.Connected);
            await Raise(Snapshot, snapshot);
        }
        catch (Exception)
        {
            // Not allowed on this ride (any more), or the service is struggling: stop listening.
            await _hub!.StopAsync();
            await SetStateAsync(LiveConnectionState.Offline);
        }
    }

    private Task SetStateAsync(LiveConnectionState state)
    {
        State = state;
        return Raise(StateChanged, state);
    }

    private static Task Raise<T>(Func<T, Task>? handler, T value) => handler?.Invoke(value) ?? Task.CompletedTask;

    /// <summary>Riders lose signal for minutes at a time; keep trying, backing off to every 30 seconds.</summary>
    private sealed class KeepTrying : IRetryPolicy
    {
        private static readonly TimeSpan[] Delays = [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

        public TimeSpan? NextRetryDelay(RetryContext context) =>
            context.PreviousRetryCount < Delays.Length ? Delays[context.PreviousRetryCount] : TimeSpan.FromSeconds(30);
    }
}
