using System.Globalization;

namespace BBG.Web.UI.Api;

/// <summary>How rides are described across the site: categories, dates and durations.</summary>
public static class RideFormat
{
    public static readonly (string Key, string Label)[] Categories =
    [
        ("DayRide", "One-day ride"),
        ("Weekend", "Weekend ride"),
        ("Expedition", "Expedition"),
    ];

    public static string Category(string key) => Categories.FirstOrDefault(c => c.Key == key).Label ?? "Ride";

    /// <summary>"22 JAN — 26 JAN 2027", or "SAT 20 DEC 2026 · 05:30" for a day ride.</summary>
    public static string Dates(RideSummary r)
    {
        var start = r.StartsAt.LocalDateTime;
        if (r.EndsAt is not { } endAt || endAt.LocalDateTime.Date == start.Date)
            return start.ToString("ddd d MMM yyyy · HH:mm", CultureInfo.InvariantCulture).ToUpperInvariant();
        var end = endAt.LocalDateTime;
        var startText = start.Year == end.Year ? start.ToString("d MMM", CultureInfo.InvariantCulture) : start.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        return $"{startText} — {end.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}".ToUpperInvariant();
    }

    /// <summary>"5 DAYS | 4 NIGHTS", or "1 DAY".</summary>
    public static string Duration(RideSummary r)
    {
        var days = Days(r);
        return days <= 1 ? "1 DAY" : $"{days} DAYS | {days - 1} NIGHT{(days == 2 ? "" : "S")}";
    }

    public static int Days(RideSummary r) =>
        r.EndsAt is { } end ? Math.Max(1, (end.LocalDateTime.Date - r.StartsAt.LocalDateTime.Date).Days + 1) : 1;

    /// <summary>"KOLKATA → NAMCHI → PELLING".</summary>
    public static string Route(RideSummary r) => string.Join(" → ", r.Route.Select(p => ShortPlace(p).ToUpperInvariant()));

    /// <summary>A place name up to its first comma: "Digha Beach, Purba Medinipur" → "Digha Beach".</summary>
    public static string ShortPlace(string place) => place.Split(',', 2)[0].Trim();
}
