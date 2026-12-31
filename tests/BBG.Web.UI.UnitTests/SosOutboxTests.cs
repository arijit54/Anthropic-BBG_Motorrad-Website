using System.Net;
using System.Security.Claims;
using System.Text.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Auth;
using BBG.Web.UI.Offline;
using BBG.Web.UI.Tracking;
using Microsoft.AspNetCore.Components.Authorization;

namespace BBG.Web.UI.UnitTests;

public sealed class SosOutboxTests
{
    private static readonly Guid Ride = Guid.NewGuid(), Me = Guid.NewGuid();
    private static readonly GeoFix Here = new(27.3, 88.6, null, null, 8, DateTimeOffset.UtcNow);

    private readonly Phone _store = new();
    private readonly Api _api = new();
    private readonly Gps _gps = new();
    private readonly SignedIn _auth = new() { Id = Me };

    private SosOutbox Open() => new(_api, _gps, _store, _auth, new SessionKeeper(new NoToken(), null!));

    [Fact]
    public async Task With_signal_it_is_sent_at_once_and_forgotten()
    {
        await using var outbox = Open();
        await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, "Crash");

        Assert.Null(outbox.Waiting);
        Assert.NotNull(outbox.LastSent);
        Assert.Equal((27.3, "Crash"), (_api.Raised.Single().Latitude, _api.Raised.Single().Message));
        Assert.Empty(_store.Items);
    }

    [Fact]
    public async Task Without_signal_it_waits_through_a_closed_app_and_goes_out_as_the_same_alert()
    {
        _api.Offline = true;
        Guid id;
        await using (var outbox = Open())
        {
            await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, "Crash");
            Assert.True(outbox.HasFailed);
            Assert.Null(outbox.LastSent);
            id = outbox.Waiting!.Id;
        }

        _api.Offline = false;
        await using var reopened = Open();
        await reopened.LoadAsync();
        await Until(() => reopened.LastSent is not null);

        Assert.All(_api.Raised, s => Assert.Equal(id, s.Id));
        Assert.Empty(_store.Items);
    }

    [Fact]
    public async Task It_is_saved_before_waiting_for_the_gps()
    {
        _gps.Answer = new TaskCompletionSource<GeoFix?>();
        await using var outbox = Open();
        var raising = outbox.RaiseAsync(Ride, "Zuluk", Me, null, null);
        Assert.Single(_store.Items);

        _gps.Answer.SetResult(Here);
        await raising;
        Assert.Equal(27.3, _api.Raised.Single().Latitude);
    }

    [Fact]
    public async Task Pressed_again_while_waiting_it_stays_one_sos_from_the_first_press()
    {
        _api.Offline = true;
        await using var outbox = Open();
        await outbox.RaiseAsync(Ride, "Zuluk", Me, null, "Crash");
        var first = outbox.Waiting!;
        await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, null);

        Assert.Equal((first.Id, first.PressedAt, "Crash"), (outbox.Waiting!.Id, outbox.Waiting.PressedAt, outbox.Waiting.Message));
        Assert.Equal(27.3, outbox.Waiting.Latitude);
    }

    [Fact]
    public async Task Withdrawn_after_a_try_the_club_is_told_it_is_over_in_case_it_got_through()
    {
        _api.Offline = true;
        await using var outbox = Open();
        await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, null);
        var id = outbox.Waiting!.Id;
        await outbox.WithdrawAsync();
        Assert.Null(outbox.Waiting);

        _api.Offline = false;
        await outbox.SendAsync();
        Assert.Equal(id, _api.Resolved.Single());
        Assert.Empty(_store.Items);
    }

    [Fact]
    public async Task A_refusal_is_shown_and_not_repeated()
    {
        _api.Status = HttpStatusCode.Forbidden;
        await using var outbox = Open();
        await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, null);
        await outbox.SendAsync();

        Assert.Equal("no", outbox.Waiting!.Refused);
        Assert.Single(_api.Raised);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task A_passing_problem_keeps_it_waiting(HttpStatusCode status)
    {
        _api.Status = status;
        await using var outbox = Open();
        await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, null);

        Assert.NotNull(outbox.Waiting);
        Assert.Null(outbox.Waiting!.Refused);
        Assert.Equal(status == HttpStatusCode.Unauthorized, outbox.NeedsSignIn);
    }

    [Fact]
    public async Task It_waits_for_the_rider_who_pressed_it_to_sign_in()
    {
        _auth.Id = null;
        await using var outbox = Open();
        await outbox.RaiseAsync(Ride, "Zuluk", Me, Here, null);
        Assert.True(outbox.NeedsSignIn);

        _auth.Id = Guid.NewGuid(); // someone else borrows the phone
        await outbox.SendAsync();
        Assert.Empty(_api.Raised);

        _auth.Id = Me;
        await outbox.SendAsync();
        Assert.Single(_api.Raised);
    }

    [Fact]
    public async Task An_old_one_is_not_sent_without_asking()
    {
        await _store.SetAsync(SosOutbox.Key, new { Sos = new WaitingSos(Guid.NewGuid(), Ride, "Zuluk", Me, null, DateTimeOffset.UtcNow.AddDays(-3)), Replies = Array.Empty<WaitingReply>() });
        await using var outbox = Open();
        await outbox.LoadAsync();
        await outbox.SendAsync();
        Assert.True(outbox.MustAsk);
        Assert.Empty(_api.Raised);

        await outbox.SendNowAsync();
        Assert.Single(_api.Raised);
    }

    [Fact]
    public async Task On_my_way_without_signal_goes_out_later()
    {
        var alert = Guid.NewGuid();
        _api.Offline = true;
        await using var outbox = Open();
        await outbox.ReplyAsync(alert, Me, resolves: false);
        Assert.True(outbox.HasWaitingReply(alert));

        _api.Offline = false;
        await outbox.SendAsync();
        Assert.False(outbox.HasWaitingReply(alert));
        Assert.Equal(alert, _api.Acknowledged.Single());
    }

    [Theory]
    [InlineData("+91 98300-12345", "+919830012345")]
    [InlineData("(033) 2222 1111", "03322221111")]
    [InlineData("112", null)]
    [InlineData("98300 12345;evil", null)]
    [InlineData(null, null)]
    public void Only_real_numbers_are_texted(string? typed, string? dialled) => Assert.Equal(dialled, EmergencyContact.Dialable(typed));

    [Fact]
    public void The_text_message_says_who_where_and_when()
    {
        var text = EmergencyText.Write("Asha", "Zuluk & back", "Crash", 27.3123456, 88.6, DateTimeOffset.Now);
        Assert.StartsWith("SOS! Asha needs help: Crash. BBG ride: Zuluk & back.", text);
        Assert.Contains("https://maps.google.com/?q=27.31235,88.6", text);
        Assert.Contains("not available", EmergencyText.Write(null, null, null, null, null, DateTimeOffset.Now));
        Assert.StartsWith("sms:+919830012345?&body=SOS%21%20", EmergencyText.Link("+919830012345", text));
        Assert.Contains("%26%20back", EmergencyText.Link(null, text));
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 50 && !done(); i++) await Task.Delay(100);
        Assert.True(done());
    }

    private sealed class Phone : IDeviceStore
    {
        public Dictionary<string, string> Items { get; } = [];
        public Task<T?> GetAsync<T>(string key) where T : class =>
            Task.FromResult(Items.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) : null);
        public Task SetAsync<T>(string key, T value) where T : class { Items[key] = JsonSerializer.Serialize(value, JsonSerializerOptions.Web); return Task.CompletedTask; }
        public Task RemoveAsync(string key) { Items.Remove(key); return Task.CompletedTask; }
    }

    private sealed class NoToken : ITokenStore
    {
        public ValueTask<string?> GetAsync() => ValueTask.FromResult<string?>(null);
        public ValueTask SetAsync(string token) => ValueTask.CompletedTask;
        public ValueTask ClearAsync() => ValueTask.CompletedTask;
    }

    private sealed class SignedIn : AuthenticationStateProvider
    {
        public Guid? Id { get; set; }
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(Id is { } id ? [new Claim("sub", id.ToString())] : []))));
    }

    private sealed class Gps : ILocationSource, IAsyncDisposable
    {
        public TaskCompletionSource<GeoFix?>? Answer { get; set; }
        public Task<GeoFix?> GetCurrentAsync(TimeSpan timeout) => Answer?.Task ?? Task.FromResult<GeoFix?>(null);
        public Task<IAsyncDisposable> WatchAsync(Func<GeoFix, Task> onFix, Func<string, Task> onError) => Task.FromResult<IAsyncDisposable>(this);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Api : ITrackingApi
    {
        public bool Offline { get; set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<WaitingSos> Raised { get; } = [];
        public List<Guid> Resolved { get; } = [];
        public List<Guid> Acknowledged { get; } = [];

        private Task<ApiResult<SosAlert>> Answer(Guid id, string status) =>
            Offline ? throw new HttpRequestException()
            : Task.FromResult(Status == HttpStatusCode.OK
                ? new ApiResult<SosAlert>(new SosAlert(id, Ride, Me, "Asha", null, null, null, status, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null), null, Status)
                : new ApiResult<SosAlert>(null, "no", Status));

        public Task<ApiResult<SosAlert>> RaiseSosAsync(Guid rideId, WaitingSos sos, CancellationToken ct = default) { Raised.Add(sos); return Answer(sos.Id, "Open"); }
        public Task<ApiResult<SosAlert>> AcknowledgeSosAsync(Guid alertId, CancellationToken ct = default) { Acknowledged.Clear(); Acknowledged.Add(alertId); return Answer(alertId, "Acknowledged"); }
        public Task<ApiResult<SosAlert>> ResolveSosAsync(Guid alertId, CancellationToken ct = default) { Resolved.Clear(); Resolved.Add(alertId); return Answer(alertId, "Resolved"); }
        public int Stops { get; private set; }
        public Task<ApiResult> StopSharingAsync(Guid rideId, CancellationToken ct = default) { Stops++; return Task.FromResult(new ApiResult(null, HttpStatusCode.NoContent)); }
        public Task<ApiResult<LiveRide>> GetLiveRideAsync(Guid rideId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<LiveSession>> StartSessionAsync(Guid rideId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<LiveSession>> EndSessionAsync(Guid rideId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ApiResult<PositionsAccepted>> ReportPositionsAsync(Guid rideId, IReadOnlyList<GeoFix> positions, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
