using System.Net.Http.Json;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.Api;

/// <summary>A rider on a ride of their own who lets others see where they are.</summary>
public sealed record RiderOut(
    Guid MemberId, string DisplayName, double Latitude, double Longitude, double? HeadingDegrees, double? AccuracyMetres,
    DateTimeOffset RecordedAt, string? DestinationName, double? DestinationLatitude, double? DestinationLongitude)
{
    public LiveRider ToLiveRider() => new(MemberId, DisplayName, false, Latitude, Longitude, null, HeadingDegrees, AccuracyMetres, RecordedAt);
}

public interface IRidersOutApi
{
    Task<ApiResult<List<RiderOut>>> ListAsync(CancellationToken ct = default);
    Task<ApiResult> ShareAsync(Guid rideId, GeoFix fix, RouteStop? destination, CancellationToken ct = default);
    Task<ApiResult> StopAsync(CancellationToken ct = default);
}

/// <summary>On the road the answer is often "no signal": that is a result (status 0), not a crash.</summary>
internal sealed class RidersOutApi(HttpClient http) : IRidersOutApi
{
    private const string NoSignal = "No connection right now.";

    public async Task<ApiResult<List<RiderOut>>> ListAsync(CancellationToken ct = default)
    {
        try { return await ApiResponseReader.ReadAsync<List<RiderOut>>(await http.GetAsync("api/tracking/riders-out", ct), ct); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { return new ApiResult<List<RiderOut>>(null, NoSignal, 0); }
    }

    public Task<ApiResult> ShareAsync(Guid rideId, GeoFix fix, RouteStop? destination, CancellationToken ct = default) =>
        SendAsync(() => http.PutAsJsonAsync("api/tracking/riders-out/me", new
        {
            rideId, position = fix, destination = destination is { } d ? new { d.Name, d.Latitude, d.Longitude } : null
        }, ct), ct);

    public Task<ApiResult> StopAsync(CancellationToken ct = default) => SendAsync(() => http.DeleteAsync("api/tracking/riders-out/me", ct), ct);

    private static async Task<ApiResult> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        try { return await ApiResponseReader.ReadAsync(await send(), ct); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { return new ApiResult(NoSignal, 0); }
    }
}
