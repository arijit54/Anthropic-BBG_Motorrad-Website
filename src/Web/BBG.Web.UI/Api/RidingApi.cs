using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using BBG.Web.UI.Riding;

namespace BBG.Web.UI.Api;

public sealed record RideLogEntry(
    Guid Id, string Name, DateTimeOffset StartedAt, DateTimeOffset EndedAt, decimal Km, int MovingMinutes, int Stops, int ClimbMetres, int? HighestMetres, int NewPlaces);

public sealed record RidingTotals(int Rides, decimal Km, int Days, int ClimbMetres, int NewPlaces, decimal LongestKm, int? HighestMetres)
{
    public static readonly RidingTotals None = new(0, 0, 0, 0, 0, 0, null);
}

/// <summary>The rider's own recorded rides as the server adds them up.</summary>
public sealed record MyRiding(bool OnLeaderboard, RidingTotals AllTime, RidingTotals ThisMonth, List<RideLogEntry> Rides);

public sealed record LeaderboardRow(string Handle, string FullName, decimal Value, bool Me);

public interface IRidingApi
{
    Task<ApiResult<MyRiding>> GetAsync(CancellationToken ct = default);
    /// <summary>Sends a ride's numbers: not its track, top speed or g-force.</summary>
    Task<ApiResult<MyRiding>> SaveAsync(DayRide ride, CancellationToken ct = default);
    Task<ApiResult<MyRiding>> RemoveAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult> ShowOnLeaderboardAsync(bool show, CancellationToken ct = default);
    /// <param name="by">Km, Days, Climb, Places or ClubRides.</param>
    /// <param name="period">month, year or all.</param>
    Task<ApiResult<List<LeaderboardRow>>> LeaderboardAsync(string by, string period, CancellationToken ct = default);
}

internal sealed class RidingApi(HttpClient http) : IRidingApi
{
    private const string Mine = "api/members/me/riding";

    public Task<ApiResult<MyRiding>> GetAsync(CancellationToken ct = default) => TryAsync<MyRiding>(() => http.GetAsync(Mine, ct), ct);

    public Task<ApiResult<MyRiding>> SaveAsync(DayRide ride, CancellationToken ct = default) => TryAsync<MyRiding>(() => http.PutAsJsonAsync($"{Mine}/rides/{ride.Id}", new
    {
        ride.Name, ride.StartedAt, ride.EndedAt, ride.Km, ride.MovingMinutes, ride.Stops, ride.ClimbMetres, ride.HighestMetres, ride.NewPlaces
    }, ct), ct);

    public Task<ApiResult<MyRiding>> RemoveAsync(Guid id, CancellationToken ct = default) => TryAsync<MyRiding>(() => http.DeleteAsync($"{Mine}/rides/{id}", ct), ct);

    public async Task<ApiResult> ShowOnLeaderboardAsync(bool show, CancellationToken ct = default)
    {
        try { return await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync($"{Mine}/leaderboard", new { show }, ct), ct); }
        catch (HttpRequestException) { return new(NoSignal, HttpStatusCode.ServiceUnavailable); }
    }

    public Task<ApiResult<List<LeaderboardRow>>> LeaderboardAsync(string by, string period, CancellationToken ct = default) =>
        TryAsync<List<LeaderboardRow>>(() => http.GetAsync(by == "ClubRides"
            ? $"api/registrations/leaderboard?period={period}" : $"api/members/leaderboard?by={by}&period={period}", ct), ct);

    private const string NoSignal = "No connection. Try again when you have signal.";

    private static async Task<ApiResult<T>> TryAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken ct) where T : class
    {
        try { return await ApiResponseReader.ReadAsync<T>(await send(), ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(null, NoSignal, HttpStatusCode.ServiceUnavailable);
        }
    }
}

public static class RideText
{
    /// <summary>Indian grouping, 1,00,000, spelled out: the website carries no culture data.</summary>
    private static readonly NumberFormatInfo Indian = new() { NumberGroupSizes = [3, 2] };

    public static string Number(double n) => n.ToString("#,0", Indian);
    public static string Km(double km) => km < 100 ? km.ToString("0.0", CultureInfo.InvariantCulture) : Number(km);
    public static string Time(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:00} min" : $"{(int)t.TotalMinutes} min";
    public static string Date(DateTimeOffset at) => at.ToLocalTime().ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
    public static string G(double g) => $"{g.ToString("0.0#", CultureInfo.InvariantCulture)} g";
    public static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{Number(n)} {many}";
}
