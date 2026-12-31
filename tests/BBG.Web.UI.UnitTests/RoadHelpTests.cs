using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public sealed class RoadHelpTests
{
    private static RoadPlace Fuel(string name, double off, params double[] passes) => new("F", 27, 88, name, "", "", false, off, passes);
    private static RoadPlace Hospital(double lat, double lon, params double[] passes) => new("M", lat, lon, "Hospital", "", "", false, 0, passes);
    private static GeoFix At(double lat, double lon) => new(lat, lon, null, null, 5, DateTimeOffset.UtcNow);

    [Fact]
    public void Finds_the_long_stretches_without_fuel()
    {
        var help = new RoadHelp([Fuel("Rongli", 0.1, 40, 260), Fuel("Far side", 6, 150)], 420); // out and back past Rongli; the other is a 6 km detour
        Assert.Equal([(40.0, 260.0, "Rongli", false), (260.0, 420.0, "Rongli", true)],
            help.LongGaps.Select(g => (g.FromKm, g.ToKm, g.Station!.Name, g.ToTheEnd)));
        Assert.Equal((150.0, "Far side"), (help.LongGaps[0].Detour!.Value.Km, help.LongGaps[0].Detour!.Value.Place.Name));
        Assert.Null(help.LongGaps[1].Detour);
        Assert.Empty(new RoadHelp([Fuel("A", 0, 90), Fuel("B", 0, 180)], 250).LongGaps);
        Assert.Null(Assert.Single(new RoadHelp([Fuel("A", 0, 130)], 200).LongGaps).Station); // nothing before it: from the start
        Assert.Empty(new RoadHelp([Fuel("A", 0, 130)], null).LongGaps); // straight lines only: no distances
    }

    [Fact]
    public void Says_to_fill_up_while_the_last_station_is_just_ahead()
    {
        var help = new RoadHelp([Fuel("Rongli", 0.1, 40)], 200);
        Assert.Null(help.FillUpFor(30));
        Assert.Equal(160, help.FillUpFor(36)!.Km);
        Assert.NotNull(help.FillUpFor(40.05));
        Assert.Null(help.FillUpFor(41));
        Assert.Null(help.FillUpFor(null));
    }

    [Fact]
    public void The_next_one_is_ahead_on_the_road_or_nearest_when_off_it()
    {
        var help = new RoadHelp([Fuel("Behind", 0, 5), Fuel("Ahead", 1.2, 22), Hospital(27.1, 88, 3)], 50);
        var next = help.Next("F", At(27, 88), 10)!;
        Assert.Equal(("Ahead", "12 km, then 1.2 km off the road"), (next.Place.Name, next.Text));

        Assert.Equal("7.0 km back the way you came", help.Next("M", At(27, 88), 10)!.Text);
        Assert.Equal("11 km north, in a straight line", help.Next("M", At(27, 88), null)!.Text);
        Assert.Null(help.Next("R", At(27, 88), 10));
    }

    private static RideClimb Climb(params (double Km, double Metres)[] points) => new([.. points.Select(p => new[] { p.Km, p.Metres })], 0, 0);

    [Fact]
    public void Tells_the_climb_to_the_next_summit()
    {
        // Up to a pass with a 60 m dip on the way, then down, then up again.
        var climb = Climb((0, 800), (5, 1400), (6, 1340), (18, 2800), (30, 1500), (40, 2500));
        Assert.Equal("Climbs 2,000 m over the next 18 km, to 2,800 m", ClimbAhead.From(climb, 0)!.Text);
        Assert.Equal("Drops 1,300 m over the next 12 km, to 1,500 m", ClimbAhead.From(climb, 18)!.Text);
        Assert.Null(ClimbAhead.From(climb, 40));
        Assert.Null(ClimbAhead.From(Climb((0, 100), (50, 120)), 0));
        Assert.Equal(1100, ClimbAhead.HeightAt(climb, 2.5));
    }

    [Fact]
    public void Google_gets_the_whole_route_in_parts_and_Mappls_one_leg()
    {
        RouteStop[] stops = [.. Enumerable.Range(0, 7).Select(i => new RouteStop($"S{i}", 27 + i * 0.1, 88.5))];
        var parts = MapApps.GoogleRoute(stops);
        Assert.Equal([("S0", "S4"), ("S4", "S6")], parts.Select(p => (p.From.Name, p.To.Name)));
        Assert.Equal("https://www.google.com/maps/dir/?api=1&origin=27.4,88.5&destination=27.6,88.5&waypoints=27.5,88.5", parts[1].Url);
        Assert.Equal(2, parts[0].Url.Split("%7C").Length - 1);
        Assert.Equal("https://www.google.com/maps/dir/?api=1&origin=27,88.5&destination=27.1,88.5", Assert.Single(MapApps.GoogleRoute(stops[..2])).Url);
        Assert.Equal("https://mappls.com/direction?places=27,88.5;27.1,88.5", MapApps.MapplsLeg(27, 88.5, 27.1, 88.5));
    }
}
