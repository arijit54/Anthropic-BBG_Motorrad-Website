using System.Net.Http.Json;

namespace BBG.Web.UI.Api;

// One small client per backend service (interface segregation): pages depend only on what they use.

public interface IIdentityApi
{
    Task<ApiResult<AuthResponse>> RegisterAsync(string email, string displayName, string password, CancellationToken ct = default);
    Task<ApiResult<AuthResponse>> LoginAsync(string email, string password, CancellationToken ct = default);
}

public interface IRidesApi
{
    Task<ApiResult<List<RideSummary>>> ListUpcomingAsync(CancellationToken ct = default);
    Task<ApiResult<RideDetails>> GetAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult> ScheduleAsync(ScheduleRideForm form, CancellationToken ct = default);
    Task<ApiResult> CancelAsync(Guid rideId, string reason, CancellationToken ct = default);
}

public interface IRegistrationsApi
{
    Task<ApiResult<Registration>> RegisterAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<List<Registration>>> ListMineAsync(CancellationToken ct = default);
    Task<ApiResult> CancelAsync(Guid registrationId, CancellationToken ct = default);
}

public interface IMembersApi
{
    Task<ApiResult<MemberProfile>> GetMyProfileAsync(CancellationToken ct = default);
    Task<ApiResult> CreateProfileAsync(ProfileForm form, CancellationToken ct = default);
    Task<ApiResult> UpdateProfileAsync(ProfileForm form, CancellationToken ct = default);
    Task<ApiResult> AddMotorcycleAsync(MotorcycleForm form, CancellationToken ct = default);
    Task<ApiResult> RemoveMotorcycleAsync(Guid motorcycleId, CancellationToken ct = default);
}

public interface INotificationsApi
{
    Task<ApiResult<List<NotificationItem>>> ListMineAsync(bool unreadOnly = false, CancellationToken ct = default);
    Task<ApiResult> MarkReadAsync(Guid notificationId, CancellationToken ct = default);
    Task<ApiResult<PushConfig>> GetPushConfigAsync(CancellationToken ct = default);
    Task<ApiResult> RegisterPushDeviceAsync(PushRegistration device, CancellationToken ct = default);
    Task<ApiResult> UnregisterPushDeviceAsync(string token, CancellationToken ct = default);
}

public interface ITrackingApi
{
    Task<ApiResult<LiveRide>> GetLiveRideAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<LiveSession>> StartSessionAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<LiveSession>> EndSessionAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<PositionsAccepted>> ReportPositionsAsync(Guid rideId, IReadOnlyList<GeoFix> positions, CancellationToken ct = default);
    Task<ApiResult<SosAlert>> RaiseSosAsync(Guid rideId, GeoFix? at, string? message, CancellationToken ct = default);
    Task<ApiResult<SosAlert>> AcknowledgeSosAsync(Guid alertId, CancellationToken ct = default);
    Task<ApiResult<SosAlert>> ResolveSosAsync(Guid alertId, CancellationToken ct = default);
}

internal sealed class IdentityApi(HttpClient http) : IIdentityApi
{
    public async Task<ApiResult<AuthResponse>> RegisterAsync(string email, string displayName, string password, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AuthResponse>(await http.PostAsJsonAsync("api/identity/register", new { email, displayName, password }, ct), ct);

    public async Task<ApiResult<AuthResponse>> LoginAsync(string email, string password, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AuthResponse>(await http.PostAsJsonAsync("api/identity/login", new { email, password }, ct), ct);
}

internal sealed class RidesApi(HttpClient http) : IRidesApi
{
    public async Task<ApiResult<List<RideSummary>>> ListUpcomingAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<RideSummary>>(await http.GetAsync("api/rides", ct), ct);

    public async Task<ApiResult<RideDetails>> GetAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RideDetails>(await http.GetAsync($"api/rides/{rideId}", ct), ct);

    public async Task<ApiResult> ScheduleAsync(ScheduleRideForm f, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/rides", new
        {
            f.Title, f.Description, f.MeetingPoint, f.Destination,
            StartsAt = new DateTimeOffset(DateTime.SpecifyKind(f.StartsAtLocal, DateTimeKind.Local)).ToUniversalTime(),
            f.DistanceKm, f.Capacity, f.Difficulty
        }, ct), ct);

    public async Task<ApiResult> CancelAsync(Guid rideId, string reason, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync($"api/rides/{rideId}/cancel", new { reason }, ct), ct);
}

internal sealed class RegistrationsApi(HttpClient http) : IRegistrationsApi
{
    public async Task<ApiResult<Registration>> RegisterAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<Registration>(await http.PostAsJsonAsync("api/registrations", new { rideId }, ct), ct);

    public async Task<ApiResult<List<Registration>>> ListMineAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<Registration>>(await http.GetAsync("api/registrations/me", ct), ct);

    public async Task<ApiResult> CancelAsync(Guid registrationId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync($"api/registrations/{registrationId}/cancel", null, ct), ct);
}

internal sealed class MembersApi(HttpClient http) : IMembersApi
{
    public async Task<ApiResult<MemberProfile>> GetMyProfileAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<MemberProfile>(await http.GetAsync("api/members/me", ct), ct);

    public async Task<ApiResult> CreateProfileAsync(ProfileForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/members/me", form, ct), ct);

    public async Task<ApiResult> UpdateProfileAsync(ProfileForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync("api/members/me", form, ct), ct);

    public async Task<ApiResult> AddMotorcycleAsync(MotorcycleForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/members/me/motorcycles", form, ct), ct);

    public async Task<ApiResult> RemoveMotorcycleAsync(Guid motorcycleId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.DeleteAsync($"api/members/me/motorcycles/{motorcycleId}", ct), ct);
}

internal sealed class NotificationsApi(HttpClient http) : INotificationsApi
{
    public async Task<ApiResult<List<NotificationItem>>> ListMineAsync(bool unreadOnly = false, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<NotificationItem>>(await http.GetAsync($"api/notifications/me?unreadOnly={unreadOnly}", ct), ct);

    public async Task<ApiResult> MarkReadAsync(Guid notificationId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync($"api/notifications/{notificationId}/read", null, ct), ct);

    public async Task<ApiResult<PushConfig>> GetPushConfigAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<PushConfig>(await http.GetAsync("api/notifications/push/config", ct), ct);

    public async Task<ApiResult> RegisterPushDeviceAsync(PushRegistration device, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync("api/notifications/push/devices", device, ct), ct);

    public async Task<ApiResult> UnregisterPushDeviceAsync(string token, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/notifications/push/devices/unregister", new { token }, ct), ct);
}

internal sealed class TrackingApi(HttpClient http) : ITrackingApi
{
    public async Task<ApiResult<LiveRide>> GetLiveRideAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<LiveRide>(await http.GetAsync($"api/tracking/rides/{rideId}", ct), ct);

    public async Task<ApiResult<LiveSession>> StartSessionAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<LiveSession>(await http.PostAsync($"api/tracking/rides/{rideId}/session/start", null, ct), ct);

    public async Task<ApiResult<LiveSession>> EndSessionAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<LiveSession>(await http.PostAsync($"api/tracking/rides/{rideId}/session/end", null, ct), ct);

    public async Task<ApiResult<PositionsAccepted>> ReportPositionsAsync(Guid rideId, IReadOnlyList<GeoFix> positions, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<PositionsAccepted>(
            await http.PostAsJsonAsync($"api/tracking/rides/{rideId}/positions", new { positions }, ct), ct);

    public async Task<ApiResult<SosAlert>> RaiseSosAsync(Guid rideId, GeoFix? at, string? message, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<SosAlert>(
            await http.PostAsJsonAsync($"api/tracking/rides/{rideId}/sos", new { at?.Latitude, at?.Longitude, message }, ct), ct);

    public async Task<ApiResult<SosAlert>> AcknowledgeSosAsync(Guid alertId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<SosAlert>(await http.PostAsync($"api/tracking/sos/{alertId}/acknowledge", null, ct), ct);

    public async Task<ApiResult<SosAlert>> ResolveSosAsync(Guid alertId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<SosAlert>(await http.PostAsync($"api/tracking/sos/{alertId}/resolve", null, ct), ct);
}
