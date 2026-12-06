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
            StartsAt = new DateTimeOffset(DateTime.SpecifyKind(f.StartsAtLocal, DateTimeKind.Local)),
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
}
