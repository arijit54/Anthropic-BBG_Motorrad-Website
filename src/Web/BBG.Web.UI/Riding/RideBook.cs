using System.Net;
using BBG.Web.UI.Api;
using BBG.Web.UI.Offline;

namespace BBG.Web.UI.Riding;

/// <summary>A finished ride as its rider sees it. The numbers from <see cref="TopSpeedKmh"/> on, and the track, stay on the phone,
/// unless the rider puts them on a picture and shares it.</summary>
/// <param name="Sent">The club's server has it, so it counts for totals, badges and the leaderboard.</param>
/// <param name="NotCounted">Why the server didn't take it.</param>
public sealed record DayRide(
    Guid Id, string Name, DateTimeOffset StartedAt, DateTimeOffset EndedAt, double Km, int MovingMinutes, int Stops, int ClimbMetres,
    int? HighestMetres, int NewPlaces, double FilledKm = 0, int? TopSpeedKmh = null, double Braking = 0, double Pull = 0, double Cornering = 0,
    int HardMoments = 0, int? Smoothness = null, bool Sent = false, string? NotCounted = null)
{
    public double AverageKmh => MovingMinutes > 0 ? Km / MovingMinutes * 60 : 0;

    /// <summary>Known only by its numbers: recorded on another phone, or before signing out.</summary>
    public static DayRide From(RideLogEntry e) =>
        new(e.Id, e.Name, e.StartedAt, e.EndedAt, (double)e.Km, e.MovingMinutes, e.Stops, e.ClimbMetres, e.HighestMetres, e.NewPlaces, Sent: true);
}

/// <summary>
/// The rider's own rides on this phone, and what the club's server knows of them. Only numbers are sent, when there is
/// signal: tracks, speeds and g-forces are kept here and nowhere else.
/// </summary>
public sealed class RideBook(IDeviceStore store, IRidingApi api)
{
    private const int Keep = 200, KeepLines = 100;
    private const string RidesKey = "bbg.riding.rides", SquaresKey = "bbg.riding.squares", SeenKey = "bbg.riding.seen",
        BadgesKey = "bbg.riding.badges", RemovedKey = "bbg.riding.removed", OwnerKey = "bbg.riding.owner";

    private sealed record Owner(Guid MemberId);
    private static string LineKey(Guid ride) => $"bbg.riding.line.{ride}";

    /// <summary>Another rider's book on this phone is closed, not opened.</summary>
    public async Task OpenAsync(Guid memberId)
    {
        if (await store.GetAsync<Owner>(OwnerKey) is { } owner && owner.MemberId != memberId) await ClearAsync();
        await store.SetAsync(OwnerKey, new Owner(memberId));
    }

    public async Task<List<DayRide>> ListAsync() => await store.GetAsync<List<DayRide>>(RidesKey) ?? [];
    public Task<string?> LineAsync(Guid ride) => store.GetAsync<string>(LineKey(ride));
    /// <summary>The server's last answer, for a page without signal.</summary>
    public Task<MyRiding?> SeenAsync() => store.GetAsync<MyRiding>(SeenKey);

    /// <summary>Everything this phone and the server know, latest first; the phone's copy says more.</summary>
    public static List<DayRide> Together(IEnumerable<DayRide> here, MyRiding? there)
    {
        var mine = here.ToList();
        var known = mine.Select(r => r.Id).ToHashSet();
        return [.. mine.Concat((there?.Rides ?? []).Where(r => !known.Contains(r.Id)).Select(DayRide.From)).OrderByDescending(r => r.StartedAt)];
    }

    public async Task<DayRide> AddAsync(Guid id, RideMeter meter)
    {
        var been = await store.GetAsync<HashSet<int>>(SquaresKey) ?? [];
        var fresh = meter.Squares.Count(s => been.Add((s.Item1 + 900) * 4000 + s.Item2 + 1800));
        var (start, end) = (meter.StartedAt!.Value, meter.LastAt!.Value);
        var ride = new DayRide(id, NameFor(start.ToLocalTime()), start, end, Math.Round(meter.Km, 1),
            Math.Max(1, (int)Math.Round(meter.Moving.TotalMinutes)), meter.Stops, (int)Math.Round(meter.ClimbMetres),
            meter.HighestMetres is { } top ? (int)Math.Round(top) : null, fresh, Math.Round(meter.FilledKm, 1),
            meter.TopSpeedKmh is { } fast ? (int)Math.Round(fast) : null,
            Math.Round(meter.Forces.Braking, 2), Math.Round(meter.Forces.Pull, 2), Math.Round(meter.Forces.Cornering, 2),
            meter.Forces.HardMoments, meter.Forces.Smoothness(meter.Km));

        await store.SetAsync(LineKey(id), RideLine.Encode(meter.Line));
        await store.SetAsync(SquaresKey, been);
        var rides = await ListAsync();
        rides.RemoveAll(r => r.Id == id);
        rides.Insert(0, ride);
        foreach (var old in rides.Skip(KeepLines)) await store.RemoveAsync(LineKey(old.Id));
        // One the server hasn't got yet is never dropped.
        await store.SetAsync(RidesKey, rides.Where((r, i) => i < Keep || !r.Sent).ToList());
        return ride;
    }

    public Task RenameAsync(Guid id, string name) =>
        ChangeAsync(id, r => r with { Name = name.Trim() is { Length: > 0 } n ? n : r.Name, Sent = false });

    public async Task RemoveAsync(Guid id)
    {
        var rides = await ListAsync();
        rides.RemoveAll(r => r.Id == id);
        await store.SetAsync(RidesKey, rides);
        await store.RemoveAsync(LineKey(id));
        await store.SetAsync(RemovedKey, (await store.GetAsync<List<Guid>>(RemovedKey) ?? []).Append(id).ToList());
        if (await SeenAsync() is { } seen) await store.SetAsync(SeenKey, seen with { Rides = [.. seen.Rides.Where(r => r.Id != id)] });
    }

    /// <summary>Sends what the server doesn't have yet, then asks for the totals. Without an answer everything waits for next time.</summary>
    public async Task<ApiResult<MyRiding>> SyncAsync()
    {
        var removed = await store.GetAsync<List<Guid>>(RemovedKey) ?? [];
        foreach (var id in removed.ToList())
        {
            if (!(await api.RemoveAsync(id)).IsSuccess) break;
            removed.Remove(id);
        }
        await store.SetAsync(RemovedKey, removed);

        foreach (var ride in (await ListAsync()).Where(r => !r.Sent && r.NotCounted is null).OrderBy(r => r.StartedAt))
        {
            var answer = await api.SaveAsync(ride);
            if (answer.IsSuccess) await ChangeAsync(ride.Id, r => r with { Sent = r.Name == ride.Name });
            else if (answer.Status == HttpStatusCode.BadRequest) await ChangeAsync(ride.Id, r => r with { NotCounted = answer.Error });
            else return answer;
        }

        var riding = await api.GetAsync();
        if (riding.Value is { } now) await store.SetAsync(SeenKey, now with { Rides = [.. now.Rides.Where(r => !removed.Contains(r.Id))] });
        return riding;
    }

    /// <summary>The badges earned since this was last asked.</summary>
    public async Task<IReadOnlyList<Badge>> NewBadgesAsync(IEnumerable<Badge> badges)
    {
        var shown = await store.GetAsync<HashSet<string>>(BadgesKey) ?? [];
        var fresh = badges.Where(b => b.Earned && shown.Add(b.Key)).ToList();
        if (fresh.Count > 0) await store.SetAsync(BadgesKey, shown);
        return fresh;
    }

    /// <summary>Signing out, while still signed in: a last try to send what waits, then everything goes.</summary>
    public async Task CloseAsync()
    {
        if ((await ListAsync()).Exists(r => !r.Sent && r.NotCounted is null)) await Task.WhenAny(SyncAsync(), Task.Delay(TimeSpan.FromSeconds(20)));
        await ClearAsync();
    }

    /// <summary>Rides are personal. What was sent comes back after signing in, without its track.</summary>
    public async Task ClearAsync()
    {
        foreach (var ride in await ListAsync()) await store.RemoveAsync(LineKey(ride.Id));
        foreach (var key in new[] { RidesKey, SquaresKey, SeenKey, BadgesKey, RemovedKey, OwnerKey, "bbg.riding.picture" }) await store.RemoveAsync(key);
    }

    private async Task ChangeAsync(Guid id, Func<DayRide, DayRide> change)
    {
        var rides = await ListAsync();
        if (rides.FindIndex(r => r.Id == id) is >= 0 and var at) rides[at] = change(rides[at]);
        await store.SetAsync(RidesKey, rides);
    }

    public static string NameFor(DateTimeOffset start) => start.Hour switch
    {
        < 4 => "Night ride", < 7 => "Sunrise ride", < 12 => "Morning ride", < 17 => "Afternoon ride", < 20 => "Evening ride", _ => "Night ride"
    };
}
