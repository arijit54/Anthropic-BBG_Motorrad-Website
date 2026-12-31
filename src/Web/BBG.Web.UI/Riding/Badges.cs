using BBG.Web.UI.Api;

namespace BBG.Web.UI.Riding;

/// <param name="Have">How far the rider is towards <paramref name="Need"/>.</param>
public sealed record Badge(string Key, string Name, string What, string Icon, double Have, double Need, string Unit)
{
    public bool Earned => Have >= Need;
    public double Share => Need <= 0 ? 1 : Math.Clamp(Have / Need, 0, 1);
    public string Progress => $"{RideText.Number(Math.Floor(Have))} of {RideText.Number(Need)}{(Unit.Length > 0 ? " " + Unit : "")}";
}

/// <summary>What a rider can earn: for riding, never for speed.</summary>
public static class Badges
{
    public static IReadOnlyList<Badge> For(MyRiding riding, int clubRides)
    {
        var t = riding.AllTime;
        var (km, high) = ((double)t.Km, (double)(t.HighestMetres ?? 0));
        return
        [
            new("first-ride", "First ride", "Record your first ride", "route", t.Rides, 1, ""),
            new("club-1", "One of us", "Join a club ride", "users", clubRides, 1, ""),
            new("day-100", "Century", "100 km in one ride", "bike", (double)t.LongestKm, 100, "km"),
            new("day-300", "Long hauler", "300 km in one ride", "bike", (double)t.LongestKm, 300, "km"),
            new("km-1000", "First 1,000", "1,000 km in all", "trophy", km, 1000, "km"),
            new("km-5000", "5,000 club", "5,000 km in all", "trophy", km, 5000, "km"),
            new("km-10000", "10,000 club", "10,000 km in all", "trophy", km, 10000, "km"),
            new("days-30", "Regular", "Ride on 30 days", "calendar", t.Days, 30, "days"),
            new("high-2000", "Hill rider", "Ride above 2,000 m", "mountain", high, 2000, "m"),
            new("high-4000", "High pass", "Ride above 4,000 m", "mountain", high, 4000, "m"),
            new("climb-everest", "Everest by road", "Climb 8,849 m in all", "mountain", t.ClimbMetres, 8849, "m"),
            new("places-25", "Explorer", "25 new places", "pin", t.NewPlaces, 25, ""),
            new("club-10", "Ten together", "Ten club rides", "users", clubRides, 10, "rides"),
            new("club-25", "Pack veteran", "25 club rides", "users", clubRides, 25, "rides")
        ];
    }

    /// <summary>Club rides ridden: a confirmed seat on a ride that has begun.</summary>
    public static int ClubRides(IEnumerable<Registration> mine, DateTimeOffset now) =>
        mine.Where(r => r.Status == "Confirmed" && r.RideStartsAt < now).Select(r => r.RideId).Distinct().Count();
}
