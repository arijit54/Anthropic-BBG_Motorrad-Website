using System.Net.Http.Json;
using BBG.Web.UI.Offline;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Api;

// One small client per backend service (interface segregation): pages depend only on what they use.

public interface IIdentityApi
{
    Task<ApiResult<AuthResponse>> RegisterAsync(string email, string displayName, string password, CancellationToken ct = default);
    Task<ApiResult<AuthResponse>> LoginAsync(string email, string password, CancellationToken ct = default);

    /// <summary>The signed-in member's account: e-mail address and whether it is verified.</summary>
    Task<ApiResult<AccountInfo>> GetMyAccountAsync(CancellationToken ct = default);

    /// <summary>A fresh access token while the current one still works.</summary>
    Task<ApiResult<AuthResponse>> RenewSessionAsync(CancellationToken ct = default);
    Task<ApiResult> VerifyEmailAsync(string token, CancellationToken ct = default);
    Task<ApiResult> ResendVerificationAsync(CancellationToken ct = default);

    /// <summary>E-mails a reset link if the address has an account; the answer is the same either way.</summary>
    Task<ApiResult> ForgotPasswordAsync(string email, CancellationToken ct = default);

    /// <summary>Sets a new password from a reset link, and signs the member in.</summary>
    Task<ApiResult<AuthResponse>> ResetPasswordAsync(string token, string newPassword, CancellationToken ct = default);
    Task<ApiResult> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default);

    /// <summary>Deletes the account and everything the club holds about the member. Asks for the password again.</summary>
    Task<ApiResult> DeleteAccountAsync(string password, CancellationToken ct = default);

    /// <summary>Captains only: every account in the club.</summary>
    Task<ApiResult<ClubAccountPage>> ListAccountsAsync(string? search = null, int page = 1, CancellationToken ct = default);

    /// <summary>Captains only: erases a rider for good. Asks for the captain's own password.</summary>
    Task<ApiResult> RemoveRiderAsync(Guid riderId, string captainPassword, CancellationToken ct = default);

    /// <summary>Captains only: makes a rider captain, or takes the role away. Asks for the captain's own password.</summary>
    Task<ApiResult> SetCaptainAsync(Guid riderId, bool isCaptain, string captainPassword, CancellationToken ct = default);
}

public interface IRidesApi
{
    Task<ApiResult<List<RideSummary>>> ListUpcomingAsync(CancellationToken ct = default);
    Task<ApiResult<RideDetails>> GetAsync(Guid rideId, CancellationToken ct = default);
    /// <summary>The hills along the ride's road; not found when they aren't known.</summary>
    Task<ApiResult<RideClimb>> GetClimbAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<Guid>> ScheduleAsync(RideForm form, CancellationToken ct = default);
    Task<ApiResult> UpdateAsync(Guid rideId, RideForm form, CancellationToken ct = default);

    /// <summary>Uploads the poster chosen in the form, or removes the current one, if the captain changed it.</summary>
    Task<ApiResult> SavePosterAsync(Guid rideId, RideForm form, CancellationToken ct = default);
    Task<ApiResult<RoutePlan>> PreviewRouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken ct = default);
    /// <summary>The road from here to one place.</summary>
    Task<ApiResult<RoutePlan>> WayAsync(RouteStop from, RouteStop to, CancellationToken ct = default);
    Task<ApiResult<List<Place>>> SearchPlacesAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken ct = default);
    Task<ApiResult<Place>> NamePlaceAsync(double latitude, double longitude, CancellationToken ct = default);
    Task<ApiResult> CancelAsync(Guid rideId, string reason, CancellationToken ct = default);
}

public interface IRegistrationsApi
{
    Task<ApiResult<Registration>> RegisterAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<List<Registration>>> ListMineAsync(CancellationToken ct = default);
    Task<ApiResult> CancelAsync(Guid registrationId, CancellationToken ct = default);

    /// <summary>Who's riding: for the ride's captains (everyone, with phones) and its registered riders (confirmed riders).</summary>
    Task<ApiResult<RideRosterInfo>> GetRosterAsync(Guid rideId, CancellationToken ct = default);
}

public interface IMembersApi
{
    Task<ApiResult<MemberProfile>> GetMyProfileAsync(CancellationToken ct = default);
    Task<ApiResult> CreateProfileAsync(ProfileForm form, CancellationToken ct = default);
    Task<ApiResult> UpdateProfileAsync(ProfileForm form, CancellationToken ct = default);
    Task<ApiResult> AddMotorcycleAsync(MotorcycleForm form, CancellationToken ct = default);
    Task<ApiResult> RemoveMotorcycleAsync(Guid motorcycleId, CancellationToken ct = default);
    Task<ApiResult> UpdateMotorcycleAsync(Guid motorcycleId, MotorcycleForm form, CancellationToken ct = default);
    Task<ApiResult> SetMotorcyclePhotoAsync(Guid motorcycleId, PreparedPhoto photo, CancellationToken ct = default);
    Task<ApiResult> RemoveMotorcyclePhotoAsync(Guid motorcycleId, CancellationToken ct = default);
    Task<ApiResult> UpdateShowcaseAsync(ShowcaseForm form, CancellationToken ct = default);
    Task<ApiResult<RiderPage>> ListRidersAsync(string? search = null, int page = 1, int pageSize = 24, CancellationToken ct = default);
    Task<ApiResult<RiderProfile>> GetRiderAsync(string handle, CancellationToken ct = default);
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
    /// <summary>Sharing was switched off on purpose, so silence from here on is no reason to worry.</summary>
    Task<ApiResult> StopSharingAsync(Guid rideId, CancellationToken ct = default);
    Task<ApiResult<SosAlert>> RaiseSosAsync(Guid rideId, WaitingSos sos, CancellationToken ct = default);
    Task<ApiResult<SosAlert>> AcknowledgeSosAsync(Guid alertId, CancellationToken ct = default);
    Task<ApiResult<SosAlert>> ResolveSosAsync(Guid alertId, CancellationToken ct = default);
}

internal sealed class IdentityApi(HttpClient http) : IIdentityApi
{
    public async Task<ApiResult<AuthResponse>> RegisterAsync(string email, string displayName, string password, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AuthResponse>(await http.PostAsJsonAsync("api/identity/register", new { email, displayName, password }, ct), ct);

    public async Task<ApiResult<AuthResponse>> LoginAsync(string email, string password, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AuthResponse>(await http.PostAsJsonAsync("api/identity/login", new { email, password }, ct), ct);

    public async Task<ApiResult<AccountInfo>> GetMyAccountAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AccountInfo>(await http.GetAsync("api/identity/me", ct), ct);

    public async Task<ApiResult<AuthResponse>> RenewSessionAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AuthResponse>(await http.PostAsync("api/identity/session/renew", null, ct), ct);

    public async Task<ApiResult> VerifyEmailAsync(string token, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/identity/verify-email", new { token }, ct), ct);

    public async Task<ApiResult> ResendVerificationAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync("api/identity/verify-email/resend", null, ct), ct);

    public async Task<ApiResult> ForgotPasswordAsync(string email, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/identity/password/forgot", new { email }, ct), ct);

    public async Task<ApiResult<AuthResponse>> ResetPasswordAsync(string token, string newPassword, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<AuthResponse>(await http.PostAsJsonAsync("api/identity/password/reset", new { token, newPassword }, ct), ct);

    public async Task<ApiResult> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/identity/password/change", new { currentPassword, newPassword }, ct), ct);

    public async Task<ApiResult> DeleteAccountAsync(string password, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync("api/identity/me/delete", new { password }, ct), ct);

    public async Task<ApiResult<ClubAccountPage>> ListAccountsAsync(string? search = null, int page = 1, CancellationToken ct = default)
    {
        var url = $"api/identity/accounts?page={page}" + (string.IsNullOrWhiteSpace(search) ? "" : $"&q={Uri.EscapeDataString(search.Trim())}");
        return await ApiResponseReader.ReadAsync<ClubAccountPage>(await http.GetAsync(url, ct), ct);
    }

    public async Task<ApiResult> RemoveRiderAsync(Guid riderId, string captainPassword, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync($"api/identity/accounts/{riderId}/remove", new { password = captainPassword }, ct), ct);

    public async Task<ApiResult> SetCaptainAsync(Guid riderId, bool isCaptain, string captainPassword, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync($"api/identity/accounts/{riderId}/captain", new { isCaptain, password = captainPassword }, ct), ct);
}

internal sealed class RidesApi(HttpClient http, IJSRuntime js) : IRidesApi
{
    public async Task<ApiResult<List<RideSummary>>> ListUpcomingAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<RideSummary>>(await http.GetAsync("api/rides", ct), ct);

    public async Task<ApiResult<RideDetails>> GetAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RideDetails>(await http.GetAsync($"api/rides/{rideId}", ct), ct);

    public async Task<ApiResult<RideClimb>> GetClimbAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RideClimb>(await http.GetAsync($"api/rides/{rideId}/climb", ct), ct);

    public async Task<ApiResult<Guid>> ScheduleAsync(RideForm f, CancellationToken ct = default)
    {
        var created = await ApiResponseReader.ReadAsync<CreatedRide>(await http.PostAsJsonAsync("api/rides", Body(f), ct), ct);
        return new ApiResult<Guid>(created.Value?.Id ?? Guid.Empty, created.Error, created.Status);
    }

    public async Task<ApiResult> UpdateAsync(Guid rideId, RideForm f, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync($"api/rides/{rideId}", Body(f), ct), ct);

    public async Task<ApiResult> SavePosterAsync(Guid rideId, RideForm form, CancellationToken ct = default)
    {
        if (form.NewPoster is { } poster)
        {
            await using var module = await js.InvokeAsync<IJSObjectReference>("import", ct, PreparedPhotoUpload.Module);
            using var body = await PreparedPhotoUpload.BuildAsync(module, poster, ct);
            var uploaded = await ApiResponseReader.ReadAsync<RidePosterImage>(await http.PutAsync($"api/rides/{rideId}/poster", body, ct), ct);
            if (!uploaded.IsSuccess) return new ApiResult(uploaded.Error, uploaded.Status);
            await module.InvokeVoidAsync("discard", ct, poster.Key);
            (form.CurrentPoster, form.NewPoster, form.RemovePoster) = (uploaded.Value, null, false);
            return new ApiResult(null, System.Net.HttpStatusCode.OK);
        }
        if (form.RemovePoster && form.CurrentPoster is not null)
        {
            var removed = await ApiResponseReader.ReadAsync(await http.DeleteAsync($"api/rides/{rideId}/poster", ct), ct);
            if (removed.IsSuccess) (form.CurrentPoster, form.RemovePoster) = (null, false);
            return removed;
        }
        return new ApiResult(null, System.Net.HttpStatusCode.OK);
    }

    public async Task<ApiResult<RoutePlan>> PreviewRouteAsync(IReadOnlyList<RouteStop> stops, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RoutePlan>(await http.PostAsJsonAsync("api/rides/route-preview", new { stops }, ct), ct);

    public async Task<ApiResult<RoutePlan>> WayAsync(RouteStop from, RouteStop to, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RoutePlan>(await http.GetAsync(FormattableString.Invariant(
            $"api/rides/way?fromLat={from.Latitude:0.######}&fromLon={from.Longitude:0.######}&toLat={to.Latitude:0.######}&toLon={to.Longitude:0.######}"), ct), ct);

    public async Task<ApiResult<List<Place>>> SearchPlacesAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken ct = default)
    {
        var url = $"api/rides/places?q={Uri.EscapeDataString(text)}";
        if (nearLatitude is { } lat && nearLongitude is { } lon) url += FormattableString.Invariant($"&lat={lat:0.#####}&lon={lon:0.#####}");
        return await ApiResponseReader.ReadAsync<List<Place>>(await http.GetAsync(url, ct), ct);
    }

    public async Task<ApiResult<Place>> NamePlaceAsync(double latitude, double longitude, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<Place>(
            await http.GetAsync(FormattableString.Invariant($"api/rides/places/at?lat={latitude:0.######}&lon={longitude:0.######}"), ct), ct);

    // Local times are sent as the same moment in UTC; the stops carry the route, the server measures it.
    private static object Body(RideForm f) => new
    {
        f.Title, f.Description,
        StartsAt = new DateTimeOffset(DateTime.SpecifyKind(f.StartsAtLocal, DateTimeKind.Local)).ToUniversalTime(),
        f.Capacity, f.Difficulty, f.Category, f.Featured,
        EndsAt = f.Category == "DayRide" || f.EndsAtLocal is null
            ? (DateTimeOffset?)null
            : new DateTimeOffset(DateTime.SpecifyKind(f.EndsAtLocal.Value, DateTimeKind.Local)).ToUniversalTime(),
        Stops = f.Stops.Select(s => s.ToStop()).ToList()
    };

    private sealed record CreatedRide(Guid Id);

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

    public async Task<ApiResult<RideRosterInfo>> GetRosterAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RideRosterInfo>(await http.GetAsync($"api/registrations/rides/{rideId}/roster", ct), ct);
}

internal sealed class MembersApi(HttpClient http, IJSRuntime js) : IMembersApi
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

    public async Task<ApiResult> UpdateMotorcycleAsync(Guid motorcycleId, MotorcycleForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync($"api/members/me/motorcycles/{motorcycleId}", form, ct), ct);

    public async Task<ApiResult> SetMotorcyclePhotoAsync(Guid motorcycleId, PreparedPhoto photo, CancellationToken ct = default)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", ct, PreparedPhotoUpload.Module);
        using var form = await PreparedPhotoUpload.BuildAsync(module, photo, ct);
        var result = await ApiResponseReader.ReadAsync(await http.PutAsync($"api/members/me/motorcycles/{motorcycleId}/photo", form, ct), ct);
        if (result.IsSuccess) await module.InvokeVoidAsync("discard", ct, photo.Key);
        return result;
    }

    public async Task<ApiResult> RemoveMotorcyclePhotoAsync(Guid motorcycleId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.DeleteAsync($"api/members/me/motorcycles/{motorcycleId}/photo", ct), ct);

    public async Task<ApiResult> UpdateShowcaseAsync(ShowcaseForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync("api/members/me/showcase", form, ct), ct);

    public async Task<ApiResult<RiderPage>> ListRidersAsync(string? search = null, int page = 1, int pageSize = 24, CancellationToken ct = default)
    {
        var url = $"api/members/riders?page={page}&pageSize={pageSize}" + (string.IsNullOrWhiteSpace(search) ? "" : $"&q={Uri.EscapeDataString(search.Trim())}");
        return await ApiResponseReader.ReadAsync<RiderPage>(await http.GetAsync(url, ct), ct);
    }

    public async Task<ApiResult<RiderProfile>> GetRiderAsync(string handle, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<RiderProfile>(await http.GetAsync($"api/members/riders/{Uri.EscapeDataString(handle)}", ct), ct);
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
        await SendAsync<LiveSession>(() => http.PostAsync($"api/tracking/rides/{rideId}/session/start", null, ct), ct);

    public async Task<ApiResult<LiveSession>> EndSessionAsync(Guid rideId, CancellationToken ct = default) =>
        await SendAsync<LiveSession>(() => http.PostAsync($"api/tracking/rides/{rideId}/session/end", null, ct), ct);

    public async Task<ApiResult<PositionsAccepted>> ReportPositionsAsync(Guid rideId, IReadOnlyList<GeoFix> positions, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<PositionsAccepted>(
            await http.PostAsJsonAsync($"api/tracking/rides/{rideId}/positions", new { positions }, ct), ct);

    public async Task<ApiResult> StopSharingAsync(Guid rideId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync($"api/tracking/rides/{rideId}/positions/stop", null, ct), ct);

    public async Task<ApiResult<SosAlert>> RaiseSosAsync(Guid rideId, WaitingSos sos, CancellationToken ct = default) =>
        await SendAsync<SosAlert>(
            () => http.PostAsJsonAsync($"api/tracking/rides/{rideId}/sos", new { sos.Latitude, sos.Longitude, sos.Message, AlertId = sos.Id, sos.PressedAt }, ct), ct);

    public async Task<ApiResult<SosAlert>> AcknowledgeSosAsync(Guid alertId, CancellationToken ct = default) =>
        await SendAsync<SosAlert>(() => http.PostAsync($"api/tracking/sos/{alertId}/acknowledge", null, ct), ct);

    public async Task<ApiResult<SosAlert>> ResolveSosAsync(Guid alertId, CancellationToken ct = default) =>
        await SendAsync<SosAlert>(() => http.PostAsync($"api/tracking/sos/{alertId}/resolve", null, ct), ct);

    /// <summary>On the road the answer is often "no signal": that is a result (status 0), not a crash.</summary>
    private static async Task<ApiResult<T>> SendAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        try { return await ApiResponseReader.ReadAsync<T>(await send(), ct); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return new ApiResult<T>(default, "No connection. Try again when you have signal.", 0);
        }
    }
}
