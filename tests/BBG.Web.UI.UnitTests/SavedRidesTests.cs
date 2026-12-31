using System.Text.Json;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;

namespace BBG.Web.UI.UnitTests;

public sealed class SavedRidesTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private readonly Phone _phone = new();
    private readonly SavedRides _rides;

    public SavedRidesTests() => _rides = new SavedRides(_phone);

    private static SavedRide Ride(bool live = true, int hoursAgo = 0)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        return new SavedRide(Me, null, new LiveRide(id, "Zuluk", Me, false, new LiveSession(id, live ? "Live" : "Ended", Me, now, null),
            [new LiveRider(Guid.NewGuid(), "Asha", false, 27.3, 88.6, null, null, 5, now)], []), now.AddHours(-hoursAgo));
    }

    [Fact]
    public async Task Positions_are_forgotten_when_the_ride_ends_or_after_a_day()
    {
        SavedRide on = Ride(), ended = Ride(live: false), old = Ride(hoursAgo: 25);
        foreach (var ride in new[] { on, ended, old }) await _rides.SaveAsync(ride);

        Assert.Single((await _rides.GetAsync(on.Live.RideId, Me))!.Live.Riders);
        Assert.Empty((await _rides.GetAsync(ended.Live.RideId, Me))!.Live.Riders);
        Assert.Empty((await _rides.GetAsync(old.Live.RideId, Me))!.Live.Riders);
        Assert.Null(await _rides.GetAsync(on.Live.RideId, Guid.NewGuid())); // someone else on this phone
    }

    [Fact]
    public async Task Only_the_latest_rides_are_kept_and_none_after_signing_out()
    {
        var saved = Enumerable.Range(0, SavedRides.Keep + 2).Select(_ => Ride()).ToList();
        foreach (var ride in saved) await _rides.SaveAsync(ride);
        Assert.Equal(saved.AsEnumerable().Reverse().Take(SavedRides.Keep).Select(r => r.Live.RideId), (await _rides.ListAsync(Me)).Select(r => r.Live.RideId));

        await _rides.ClearAsync();
        Assert.Empty(_phone.Items);
    }

    private sealed class Phone : IDeviceStore
    {
        public Dictionary<string, string> Items { get; } = [];
        public Task<T?> GetAsync<T>(string key) where T : class =>
            Task.FromResult(Items.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) : null);
        public Task SetAsync<T>(string key, T value) where T : class { Items[key] = JsonSerializer.Serialize(value, JsonSerializerOptions.Web); return Task.CompletedTask; }
        public Task RemoveAsync(string key) { Items.Remove(key); return Task.CompletedTask; }
    }
}
