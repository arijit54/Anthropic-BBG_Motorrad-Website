using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Offline;

/// <summary>
/// The places and the hills along a ride's road. Both are kept on the phone once seen, so they are there without signal
/// whether or not the rider downloaded the map.
/// </summary>
public sealed class RoadGuides(OfflineMaps maps, IRidesApi rides, IJSRuntime js)
{
    private sealed record Kept(List<RoadPlace> Places, double At);
    private sealed record KeptClimb(string Key, RideClimb Climb);

    private static readonly TimeSpan Fresh = TimeSpan.FromDays(14), Patience = TimeSpan.FromSeconds(40);
    private IJSObjectReference? _places, _store;

    /// <summary>Null when the club has no places yet, or the phone doesn't know them and there is no signal.</summary>
    public async Task<IReadOnlyList<RoadPlace>?> GetPlacesAsync(RideDetails ride)
    {
        if (!ride.HasRoute) return null;
        var stops = ride.Stops!.Where(s => PlaceKinds.OfStop(s.Kind) is not null)
            .Select(s => new object[] { PlaceKinds.OfStop(s.Kind)!, s.Latitude, s.Longitude, s.Name, "", "" }).ToList();
        var key = OfflineMaps.RouteKey(ride) + "|" + string.Join('|', stops.Select(s => FormattableString.Invariant($"{s[0]}{s[1]},{s[2]},{s[3]}")));
        Kept? kept = null;
        try
        {
            _places ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/places.js");
            kept = await _places.InvokeAsync<Kept?>("saved", ride.Id, key);
            if (kept is not null && DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds((long)kept.At) < Fresh) return kept.Places;
            using var limit = new CancellationTokenSource(Patience);
            return await maps.UrlAsync(limit.Token) is { } url
                ? await _places.InvokeAsync<List<RoadPlace>?>("load", limit.Token, url, ride.Id, key, OfflineMaps.Line(ride), stops) ?? kept?.Places
                : kept?.Places;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JSException) { return kept?.Places; }
    }

    public async Task<RideClimb?> GetClimbAsync(RideDetails ride)
    {
        if (ride.RouteGeometry is not { Length: > 0 }) return null;
        var key = OfflineMaps.RouteKey(ride);
        try
        {
            _store ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/offline-map.js");
            if (await _store.InvokeAsync<KeptClimb?>("kept", ride.Id, "climb") is { } kept && kept.Key == key) return kept.Climb;
            using var limit = new CancellationTokenSource(Patience);
            if ((await rides.GetClimbAsync(ride.Id, limit.Token)).Value is not { Points.Count: > 1 } climb) return null;
            await _store.InvokeVoidAsync("keep", ride.Id, "climb", new KeptClimb(key, climb));
            return climb;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JSException) { return null; }
    }

    /// <summary>Both, so they are on the phone before the signal goes.</summary>
    public Task KeepAsync(RideDetails ride) => Task.WhenAll(GetPlacesAsync(ride), GetClimbAsync(ride));
}
