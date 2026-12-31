using BBG.Web.UI.Api;

namespace BBG.Web.UI.Offline;

/// <summary>What a page can show: first what the phone kept (<paramref name="SavedAt"/> says since when), then the server's answer.</summary>
/// <param name="SavedAt">Null for the server's answer.</param>
/// <param name="Error">The server didn't answer. With a <paramref name="SavedAt"/> the kept copy is all there is.</param>
public sealed record SeenAnswer<T>(T? Value, DateTimeOffset? SavedAt, string? Error) where T : class;

/// <summary>
/// The public lists a page showed last time (rides, photos, stories), kept on the phone so the page opens at once while
/// the club's servers wake up, and without signal. Only what anyone may see: nothing about members is kept here.
/// </summary>
public sealed class LastSeen(IDeviceStore store, TimeProvider? time = null)
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private sealed record Kept<T>(T Value, DateTimeOffset At);

    /// <param name="asking">The request, already on its way.</param>
    /// <param name="still">Drops what is out of date from the kept copy; null when nothing worth showing is left.</param>
    public async IAsyncEnumerable<SeenAnswer<T>> ReadAsync<T>(string page, Task<ApiResult<T>> asking, Func<T, T?>? still = null) where T : class
    {
        var key = $"bbg.seen.{page}";
        SeenAnswer<T>? saved = null;
        if (await store.GetAsync<Kept<T>>(key) is { Value: { } value } kept && _time.GetUtcNow() - kept.At < KeepFor
            && (still is null ? value : still(value)) is { } shown)
        {
            saved = new(shown, kept.At, null);
            if (!asking.IsCompleted) yield return saved;
        }

        var result = await asking;
        if (result.Value is { } fresh)
        {
            await store.SetAsync(key, new Kept<T>(fresh, _time.GetUtcNow()));
            yield return new(fresh, null, null);
        }
        else
        {
            yield return saved is null ? new(null, null, result.Error) : saved with { Error = result.Error ?? "" };
        }
    }

    /// <summary>The rides of a kept calendar that are still ahead.</summary>
    public static List<RideSummary>? StillAhead(List<RideSummary> rides) =>
        rides.Where(r => r.StartsAt > DateTimeOffset.UtcNow).ToList() is { Count: > 0 } ahead ? ahead : null;

    public static List<T>? Any<T>(List<T> list) => list.Count > 0 ? list : null;
}
