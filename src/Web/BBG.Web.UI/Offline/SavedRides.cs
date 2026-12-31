using BBG.Web.UI.Api;

namespace BBG.Web.UI.Offline;

/// <summary>What the phone last knew about a ride: the plan, and who was where.</summary>
public sealed record SavedRide(Guid MemberId, RideDetails? Ride, LiveRide Live, DateTimeOffset SavedAt);

/// <summary>
/// The rider's latest rides, kept on the phone so the live map and the route open without signal. Positions are only
/// kept while tracking is on, like on the server, and nothing is kept after signing out.
/// </summary>
public sealed class SavedRides(IDeviceStore store)
{
    /// <summary>Room for today's ride and the next; long routes are large and the browser's store is small.</summary>
    public const int Keep = 3;
    /// <summary>A phone that never heard the ride ended still forgets where everyone was.</summary>
    private static readonly TimeSpan PositionsFor = TimeSpan.FromHours(24);
    private const string IndexKey = "bbg.rides.saved";

    private static string KeyOf(Guid rideId) => $"bbg.ride.{rideId}";

    public async Task<SavedRide?> GetAsync(Guid rideId, Guid? memberId) =>
        memberId is { } me && await store.GetAsync<SavedRide>(KeyOf(rideId)) is { } saved && saved.MemberId == me
            ? DateTimeOffset.UtcNow - saved.SavedAt > PositionsFor ? saved with { Live = saved.Live with { Riders = [] } } : saved
            : null;

    public async Task<IReadOnlyList<SavedRide>> ListAsync(Guid? memberId)
    {
        var rides = new List<SavedRide>();
        foreach (var id in await IndexAsync())
            if (await GetAsync(id, memberId) is { } saved) rides.Add(saved);
        return rides;
    }

    public async Task SaveAsync(SavedRide ride)
    {
        if (ride.Live.Session is not { IsLive: true }) ride = ride with { Live = ride.Live with { Riders = [] } };
        await store.SetAsync(KeyOf(ride.Live.RideId), ride);

        var index = await IndexAsync();
        if (index.FirstOrDefault() == ride.Live.RideId) return;
        index.Remove(ride.Live.RideId);
        index.Insert(0, ride.Live.RideId);
        foreach (var old in index.Skip(Keep)) await store.RemoveAsync(KeyOf(old));
        await store.SetAsync(IndexKey, index.Take(Keep).ToList());
    }

    public async Task RemoveAsync(Guid rideId)
    {
        await store.RemoveAsync(KeyOf(rideId));
        var index = await IndexAsync();
        if (index.Remove(rideId)) await store.SetAsync(IndexKey, index);
    }

    public async Task ClearAsync()
    {
        foreach (var id in await IndexAsync()) await store.RemoveAsync(KeyOf(id));
        await store.RemoveAsync(IndexKey);
    }

    private async Task<List<Guid>> IndexAsync() => await store.GetAsync<List<Guid>>(IndexKey) ?? [];
}
