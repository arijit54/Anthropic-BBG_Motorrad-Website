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

    /// <summary>"22 Jan — 26 Jan 2027", or "Sat 20 Dec 2026 · 05:30" for a day ride.</summary>
    public static string Dates(RideSummary r)
    {
        var start = r.StartsAt.LocalDateTime;
        if (r.EndsAt is not { } endAt || endAt.LocalDateTime.Date == start.Date)
            return start.ToString("ddd d MMM yyyy · HH:mm", CultureInfo.InvariantCulture);
        var end = endAt.LocalDateTime;
        var startText = start.Year == end.Year ? start.ToString("d MMM", CultureInfo.InvariantCulture) : start.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        return $"{startText} — {end.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
    }

    /// <summary>"5 days · 4 nights", or "1 day".</summary>
    public static string Duration(RideSummary r)
    {
        var days = Days(r);
        return days <= 1 ? "1 day" : $"{days} days · {days - 1} night{(days == 2 ? "" : "s")}";
    }

    public static int Days(RideSummary r) =>
        r.EndsAt is { } end ? Math.Max(1, (end.LocalDateTime.Date - r.StartsAt.LocalDateTime.Date).Days + 1) : 1;

    /// <summary>"Kolkata → Namchi → Pelling".</summary>
    public static string Route(RideSummary r) => string.Join(" → ", r.Route.Select(p => ShortPlace(p)));

    /// <summary>A place name up to its first comma: "Digha Beach, Purba Medinipur" → "Digha Beach".</summary>
    public static string ShortPlace(string place) => place.Split(',', 2)[0].Trim();
}
