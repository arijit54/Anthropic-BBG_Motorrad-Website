using System.Globalization;
using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <summary>A place along the ride: fuel, medical help, repair, food or a stay.</summary>
/// <param name="Off">Km from the road; <paramref name="Passes"/>: where along it the ride goes by, km from the start.</param>
/// <param name="Planned">One of the ride's own stops.</param>
public sealed record RoadPlace(
    string Kind, double Latitude, double Longitude, string Name, string Detail, string Phone, bool Planned, double Off, IReadOnlyList<double> Passes)
{
    public string Title => Name.Length > 0 ? Name : Detail.Length > 0 ? Detail : PlaceKinds.Label(Kind);
}

public static class PlaceKinds
{
    public static readonly (string Key, string Label, string Icon)[] All =
        [("F", "Fuel", "fuel"), ("M", "Medical", "medical"), ("R", "Repair", "repair"), ("E", "Food", "food"), ("S", "Stays", "bed")];

    public static string Label(string kind) => All.FirstOrDefault(k => k.Key == kind).Label ?? "Place";
    public static string Icon(string kind) => All.FirstOrDefault(k => k.Key == kind).Icon ?? "pin";

    /// <summary>The ride's own stops count too: a captain who knows a pump the map lacks plans a fuel stop there.</summary>
    public static string? OfStop(string? stopKind) => stopKind switch { "Fuel" => "F", "Food" => "E", "Overnight" => "S", _ => null };
}

/// <summary>
/// A stretch of the ride with no fuel station on the map, which knows only some of them: never say there is none.
/// <paramref name="Station"/> is the last one before it, null at the start.
/// </summary>
public sealed record FuelGap(double FromKm, double ToKm, RoadPlace? Station, bool ToTheEnd)
{
    /// <summary>The shortest detour to one within the stretch, and where along the road to turn off.</summary>
    public (double Km, RoadPlace Place)? Detour { get; init; }
    public double Km => ToKm - FromKm;
}

public sealed record HelpAhead(RoadPlace Place, RiderDistance Distance, string? Direction, bool Back = false)
{
    /// <summary>"12 km", "3 km south" (straight), and the detour where there is one.</summary>
    public string Text => Direction is null
        ? Distance.Text + (Back ? " back the way you came" : "") + (Place.Off >= 0.3 ? $", then {new RiderDistance(Place.Off, false).Text} off the road" : "")
        : $"{Distance.Text} {Direction}, in a straight line";
}

/// <summary>What the places along the ride mean for a rider: the next of each kind, and where to fill up.</summary>
public sealed class RoadHelp
{
    /// <summary>A stretch this long without fuel is worth planning for, on any motorcycle.</summary>
    public const double LongKm = 100;
    /// <summary>Further off the road than this, a station doesn't end a stretch.</summary>
    private const double ByTheRoadKm = 2;
    private const double SayFromKm = 5;

    private readonly List<(double Km, RoadPlace Place)> _passes;

    /// <param name="lengthKm">The road's length; null when the ride has only straight lines, along which distances mean nothing.</param>
    public RoadHelp(IReadOnlyList<RoadPlace> places, double? lengthKm)
    {
        Places = places;
        _passes = lengthKm is null ? [] : [.. places.SelectMany(p => p.Passes.Select(km => (km, p))).OrderBy(p => p.km)];
        if (lengthKm is not { } end) return;

        var (at, last) = (0.0, (RoadPlace?)null);
        foreach (var (km, place) in _passes.Where(p => p.Place.Kind == "F" && p.Place.Off <= ByTheRoadKm))
        {
            if (km - at >= LongKm) AddGap(new FuelGap(at, km, last, false));
            (at, last) = (km, place);
        }
        if (end - at >= LongKm) AddGap(new FuelGap(at, end, last, true));
    }

    private void AddGap(FuelGap gap)
    {
        var within = _passes.Where(p => p.Place.Kind == "F" && p.Place.Off > ByTheRoadKm && p.Km > gap.FromKm && p.Km < gap.ToKm).ToList();
        LongGaps.Add(gap with { Detour = within.Count == 0 ? null : within.MinBy(p => p.Place.Off) });
    }

    public IReadOnlyList<RoadPlace> Places { get; }
    public List<FuelGap> LongGaps { get; } = [];
    public bool KnowsFuel => Places.Any(p => p.Kind == "F");

    /// <summary>The next one along the road, else the last one passed; as the crow flies when the rider isn't on the road.</summary>
    public HelpAhead? Next(string kind, GeoFix fix, double? kmFromStart)
    {
        if (kmFromStart is { } km)
        {
            var along = _passes.Where(p => p.Place.Kind == kind).ToList();
            if (along.Count > 0)
            {
                var next = along.FindIndex(p => p.Km > km);
                var (at, place) = next >= 0 ? along[next] : along[^1];
                return new HelpAhead(place, new RiderDistance(Math.Abs(at - km), ByRoad: true), null, Back: next < 0);
            }
        }
        return Places.Where(p => p.Kind == kind)
            .Select(p => (Place: p, Km: RiderDistances.StraightKm(fix.Latitude, fix.Longitude, p.Latitude, p.Longitude)))
            .OrderBy(p => p.Km).Take(1)
            .Select(p => new HelpAhead(p.Place, new RiderDistance(p.Km, ByRoad: false), TrailGuide.Direction(fix.Latitude, fix.Longitude, p.Place.Latitude, p.Place.Longitude)))
            .FirstOrDefault();
    }

    /// <summary>The long stretch about to begin, while its last station is still just ahead.</summary>
    public FuelGap? FillUpFor(double? kmFromStart) => kmFromStart is { } km
        ? LongGaps.FirstOrDefault(g => g.Station is not null && km >= g.FromKm - SayFromKm && km < g.FromKm + 0.1)
        : null;
}

/// <summary>The climb from here to the next summit, or the descent to the next valley.</summary>
public sealed record ClimbAhead(double Km, int Metres, int ToHeight)
{
    private const double WorthSaying = 50;

    public string Text => Metres > 0
        ? $"Climbs {Number(Metres)} m over the next {Distance}, to {Number(ToHeight)} m"
        : $"Drops {Number(-Metres)} m over the next {Distance}, to {Number(ToHeight)} m";

    private string Distance => new RiderDistance(Km, true).Text;

    public static string Number(double value) => value.ToString("#,0", CultureInfo.InvariantCulture);

    public static ClimbAhead? From(RideClimb climb, double kmFromStart)
    {
        var here = HeightAt(climb, kmFromStart);
        var (sign, best, bestKm) = (0, here, kmFromStart);
        foreach (var p in climb.Points)
        {
            if (p[0] <= kmFromStart) continue;
            if (sign == 0)
            {
                if (Math.Abs(p[1] - here) < WorthSaying) continue;
                sign = Math.Sign(p[1] - here);
            }
            if ((p[1] - best) * sign >= 0) (best, bestKm) = (p[1], p[0]);
            // A dip on the way up doesn't end the climb unless it is a real one.
            else if ((best - p[1]) * sign > Math.Max(WorthSaying, 0.15 * Math.Abs(best - here))) break;
        }
        return sign == 0 ? null : new ClimbAhead(bestKm - kmFromStart, (int)(Math.Round((best - here) / 10) * 10), (int)(Math.Round(best / 10) * 10));
    }

    public static double HeightAt(RideClimb climb, double km)
    {
        var points = climb.Points;
        if (km <= points[0][0]) return points[0][1];
        for (var i = 1; i < points.Count; i++)
            if (points[i][0] >= km)
            {
                var (a, b) = (points[i - 1], points[i]);
                return b[0] == a[0] ? b[1] : a[1] + (b[1] - a[1]) * (km - a[0]) / (b[0] - a[0]);
            }
        return points[^1][1];
    }
}
