using Microsoft.JSInterop;

namespace BBG.Web.UI.Riding;

/// <param name="RideId">The ride being recorded, or left unfinished when the app was closed.</param>
/// <param name="Running">GPS readings are being written right now.</param>
/// <param name="Problem">Why no readings come in, for the rider.</param>
public sealed record TapeState(Guid RideId, Guid MemberId, bool Running, string? Problem);

/// <summary>
/// Writes GPS readings down as they come, on the phone, and keeps them until the ride is finished: a closed app or an
/// empty battery loses none. The website uses the browser's GPS; the Android app a service that goes on with the screen off.
/// </summary>
public interface IRideTape
{
    /// <summary>Records on with the screen off or another app open.</summary>
    bool WorksInBackground { get; }

    /// <summary>Null when there is no ride on the tape.</summary>
    Task<TapeState?> GetAsync();

    /// <summary>Starts writing: a new ride, or on from where the same one stopped. Null, or what is in the way.</summary>
    Task<string?> StartAsync(Guid rideId, Guid memberId);

    /// <summary>The readings after the first <paramref name="skip"/>, at most <see cref="Batch"/>.</summary>
    Task<IReadOnlyList<RideFix>> ReadAsync(int skip);

    /// <summary>Stops the GPS; what is written stays.</summary>
    Task StopAsync();
    Task ClearAsync();

    public const int Batch = 2000;
}

/// <summary><see cref="IRideTape"/> over the browser's GPS and its database (wwwroot/js/ride-tape.js). The screen has to stay on.</summary>
internal sealed class BrowserRideTape(IJSRuntime js) : IRideTape
{
    private IJSObjectReference? _module;

    public bool WorksInBackground => false;

    public Task<TapeState?> GetAsync() => CallAsync<TapeState?>("state");
    public async Task<string?> StartAsync(Guid rideId, Guid memberId)
    {
        try { return await (await ModuleAsync()).InvokeAsync<string?>("start", rideId, memberId); }
        catch (JSException) { return "Recording couldn't start. Check your connection and try again."; }
    }

    public async Task<IReadOnlyList<RideFix>> ReadAsync(int skip) =>
        [.. (await CallAsync<double?[][]>("read", skip, IRideTape.Batch) ?? []).Select(f =>
            new RideFix(DateTimeOffset.FromUnixTimeMilliseconds((long)f[0]!), f[1]!.Value, f[2]!.Value, f[3], f[4], f[5], f[6]))];

    public Task StopAsync() => CallAsync<object?>("stop");
    public Task ClearAsync() => CallAsync<object?>("clear");

    private async Task<T?> CallAsync<T>(string name, params object?[] args)
    {
        try { return await (await ModuleAsync()).InvokeAsync<T>(name, args); }
        catch (JSException) { return default; }
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/ride-tape.js");
}
