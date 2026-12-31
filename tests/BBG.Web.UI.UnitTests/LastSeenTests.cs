using System.Net;
using System.Text.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;

namespace BBG.Web.UI.UnitTests;

public sealed class LastSeenTests
{
    private readonly Phone _phone = new();
    private readonly Clock _clock = new();
    private readonly LastSeen _seen;

    public LastSeenTests() => _seen = new LastSeen(_phone, _clock);

    private static RideSummary Ride(string title, int inDays) =>
        new(Guid.NewGuid(), title, "Kolkata", "Zuluk", DateTimeOffset.UtcNow.AddDays(inDays), 700, "Hard", "Scheduled", 10, 4, Via: ["Siliguri"]);

    private static ApiResult<List<RideSummary>> Answer(params RideSummary[] rides) => new([.. rides], null, HttpStatusCode.OK);
    private static readonly ApiResult<List<RideSummary>> Asleep = new(null, "Try again later.", HttpStatusCode.ServiceUnavailable);

    private async Task<List<(string? First, bool Saved, string? Error)>> Read(Task<ApiResult<List<RideSummary>>> asking, Action? afterFirst = null)
    {
        var shown = new List<(string?, bool, string?)>();
        await foreach (var a in _seen.ReadAsync("rides", asking, LastSeen.StillAhead))
        {
            shown.Add((a.Value?.FirstOrDefault()?.Title, a.SavedAt is not null, a.Error));
            afterFirst?.Invoke();
        }
        return shown;
    }

    [Fact]
    public async Task The_kept_rides_show_until_the_server_answers()
    {
        Assert.Equal([("Zuluk", false, null)], await Read(Task.FromResult(Answer(Ride("Zuluk", 20))))); // nothing kept yet

        var waking = new TaskCompletionSource<ApiResult<List<RideSummary>>>();
        var shown = await Read(waking.Task, () => waking.TrySetResult(Answer(Ride("Tawang", 5))));
        Assert.Equal([("Zuluk", true, null), ("Tawang", false, null)], shown);
        Assert.Equal([("Tawang", true, "Try again later.")], await Read(Task.FromResult(Asleep))); // no answer: what is kept stays
    }

    [Fact]
    public async Task Rides_that_have_left_and_old_copies_are_not_shown()
    {
        await Read(Task.FromResult(Answer(Ride("Left", -1), Ride("Ahead", 3))));
        Assert.Equal([("Ahead", true, "Try again later.")], await Read(Task.FromResult(Asleep)));

        _clock.Now += LastSeen.KeepFor;
        Assert.Equal([(null, false, "Try again later.")], await Read(Task.FromResult(Asleep)));

        await Read(Task.FromResult(Answer(Ride("Left", -1))));
        Assert.Equal([(null, false, "Try again later.")], await Read(Task.FromResult(Asleep)));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Phone : IDeviceStore
    {
        private readonly Dictionary<string, string> _items = [];
        public Task<T?> GetAsync<T>(string key) where T : class =>
            Task.FromResult(_items.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) : null);
        public Task SetAsync<T>(string key, T value) where T : class { _items[key] = JsonSerializer.Serialize(value, JsonSerializerOptions.Web); return Task.CompletedTask; }
        public Task RemoveAsync(string key) { _items.Remove(key); return Task.CompletedTask; }
    }
}
