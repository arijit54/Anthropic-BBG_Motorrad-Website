using System.Net;
using System.Net.Http.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Offline;

/// <param name="Route">Tells whether the ride's route has changed since.</param>
/// <param name="Complete">False while an interrupted download waits to go on.</param>
/// <param name="Usable">An older complete version can be shown meanwhile.</param>
public sealed record SavedMap(double Bytes, string Route, bool Complete, bool Usable);

/// <summary>
/// The detailed map along a ride's route, kept on the phone (wwwroot/js/offline-map.js). It comes from the club's own
/// map file in Azure storage; the gateway says where that is.
/// </summary>
public sealed class OfflineMaps(HttpClient gateway, IJSRuntime js)
{
    private sealed record Where(string? Url);
    private sealed record Outcome(string Status);

    private IJSObjectReference? _module;

    public async Task<SavedMap?> GetSavedAsync(Guid rideId)
    {
        try { return await (await ModuleAsync()).InvokeAsync<SavedMap?>("saved", rideId); }
        catch (JSException) { return null; }
    }

    /// <summary>The download's size in bytes; 0 when there is no map to download (yet), null when that can't be asked now.</summary>
    public async Task<double?> MeasureAsync(RideDetails ride)
    {
        try
        {
            return await UrlAsync() is { } url ? await (await ModuleAsync()).InvokeAsync<double>("measure", url, Line(ride)) : 0;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JSException) { return null; }
    }

    /// <returns>Null when saved or cancelled, else what went wrong.</returns>
    public async Task<string?> DownloadAsync(RideDetails ride, Func<double, Task> onProgress)
    {
        const string failed = "The download stopped. What arrived is kept: try again when the signal is better.";
        using var callbacks = DotNetObjectReference.Create(new Callbacks(onProgress));
        try
        {
            if (await UrlAsync() is not { } url) return "The club's offline map isn't available right now.";
            var outcome = await (await ModuleAsync()).InvokeAsync<Outcome>("download", Timeout.InfiniteTimeSpan, url, ride.Id, Line(ride), RouteKey(ride), callbacks);
            return outcome.Status switch
            {
                "saved" or "cancelled" => null,
                "full" => "This phone has too little free space for the map.",
                _ => failed
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JSException) { return failed; }
    }

    public async Task CancelAsync(Guid rideId) => await (await ModuleAsync()).InvokeVoidAsync("cancel", rideId);

    public async Task RemoveAsync(Guid rideId) => await (await ModuleAsync()).InvokeVoidAsync("remove", rideId);

    /// <summary>The route's fingerprint: a map downloaded for another route is out of date.</summary>
    public static string RouteKey(RideDetails ride)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in ride.RouteGeometry ?? string.Join('|', Line(ride).Select(p => $"{p[0]:0.#####},{p[1]:0.#####}"))) hash = (hash ^ c) * 1099511628211UL;
        return hash.ToString("x");
    }

    internal static double[][] Line(RideDetails ride)
    {
        var road = RiderDistances.Decode(ride.RouteGeometry);
        return road.Count > 1 ? [.. road.Select(p => new[] { p.Lat, p.Lon })] : [.. (ride.Stops ?? []).Select(s => new[] { s.Latitude, s.Longitude })];
    }

    internal async Task<string?> UrlAsync(CancellationToken ct = default)
    {
        using var answer = await gateway.GetAsync("api/offline-map", ct);
        return answer.StatusCode == HttpStatusCode.OK ? (await answer.Content.ReadFromJsonAsync<Where>())?.Url : null;
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/offline-map.js");

    internal sealed class Callbacks(Func<double, Task> onProgress)
    {
        [JSInvokable] public Task OnProgress(double share) => onProgress(share);
    }
}
