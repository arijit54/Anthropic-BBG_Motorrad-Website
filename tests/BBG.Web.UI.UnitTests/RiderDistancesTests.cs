using System.Text;
using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public sealed class RiderDistancesTests
{
    // 0.01° of latitude is 1.11 km.
    private static LiveRider At(string name, double lat, double lon = 88.0) =>
        new(Guid.NewGuid(), name, false, lat, lon, null, null, 5, DateTimeOffset.UnixEpoch);

    private static string Encode(params (double Lat, double Lon)[] points)
    {
        var text = new StringBuilder();
        int lat = 0, lon = 0;
        foreach (var p in points)
        {
            var (y, x) = ((int)Math.Round(p.Lat * 1e5), (int)Math.Round(p.Lon * 1e5));
            Write(y - lat); Write(x - lon);
            (lat, lon) = (y, x);
        }
        return text.ToString();

        void Write(int v)
        {
            v = v < 0 ? ~(v << 1) : v << 1;
            for (; v >= 0x20; v >>= 5) text.Append((char)((0x20 | (v & 0x1f)) + 63));
            text.Append((char)(v + 63));
        }
    }

    [Fact]
    public void A_silent_rider_may_be_further_along_the_road_but_not_past_its_end()
    {
        var road = new RiderDistances(Encode((27.00, 88.0), (27.05, 88.0), (27.10, 88.0))); // 11.1 km north
        var ahead = road.Ahead(At("A", 27.02), 5)!;
        Assert.Equal((5.0, false), (Math.Round(ahead.Km, 2), ahead.ToTheEnd));
        Assert.Equal([27.02, 27.05, 27.065], ahead.Points.Select(p => Math.Round(p[0], 3)));
        Assert.All(ahead.Points, p => Assert.Equal(88.0, p[1], 4));

        Assert.Equal((8.9, true), (Math.Round(road.Ahead(At("A", 27.02), 60)!.Km, 1), road.Ahead(At("A", 27.02), 60)!.ToTheEnd));
        Assert.Null(road.Ahead(At("Off the road", 27.02, 88.2), 5));
        Assert.Null(new RiderDistances().Ahead(At("No road", 27.02), 5));
        Assert.Null(new RiderDistances(Encode((27.00, 88.0), (27.10, 88.0), (27.00, 88.0))).Ahead(At("Out or back?", 27.05), 5));
    }

    [Fact]
    public void Without_a_planned_road_the_distance_is_a_straight_line()
    {
        var d = new RiderDistances().Between(At("A", 27.00), At("B", 27.01));
        Assert.Equal(1.11, d.Km, 2);
        Assert.False(d.ByRoad);
        Assert.Equal("1.1 km", d.Text);
    }

    [Fact]
    public void On_the_planned_road_the_distance_follows_it_round_the_valley()
    {
        // Up one side of a valley, across the head, down the other: 1 km apart as the crow flies, over 20 by road.
        var road = Encode((27.0, 88.0), (27.1, 88.0), (27.1, 88.01), (27.0, 88.01));
        var d = new RiderDistances(road).Between(At("A", 27.0, 88.0), At("B", 27.0, 88.01));
        Assert.True(d.ByRoad);
        Assert.Equal(23.2, d.Km, 1);
    }

    [Fact]
    public void A_rider_away_from_the_road_is_measured_straight()
    {
        var road = Encode((27.0, 88.0), (27.1, 88.0));
        Assert.False(new RiderDistances(road).Between(At("A", 27.0), At("B", 27.05, 88.05)).ByRoad);
    }

    [Fact]
    public void On_an_out_and_back_ride_two_riders_together_are_not_a_whole_ride_apart()
    {
        var road = Encode((27.0, 88.0), (27.1, 88.0), (27.0, 88.0));
        var distances = new RiderDistances(road);
        Assert.Equal(0.55, distances.Between(At("A", 27.02), At("B", 27.025, 88.0001)).Km, 1);
        // At the start, which is also the finish.
        Assert.Equal(1.11, distances.Between(At("A", 27.0), At("B", 27.01)).Km, 1);
        // Around the turning point, where the road doubles back beside itself.
        Assert.Equal(1.11, distances.Between(At("A", 27.099), At("B", 27.089)).Km, 1);
    }

    [Fact]
    public void A_moved_rider_is_measured_from_the_new_place()
    {
        var distances = new RiderDistances(Encode((27.0, 88.0), (27.1, 88.0)));
        var (a, b) = (At("A", 27.0), At("B", 27.01));
        Assert.Equal(1.11, distances.Between(a, b).Km, 2);
        Assert.Equal(2.22, distances.Between(a, b with { Latitude = 27.02 }).Km, 2);
    }

    [Fact]
    public void Gaps_join_a_convoy_as_a_chain_whatever_the_order()
    {
        var (lead, middle, tail) = (At("Lead", 27.03), At("Middle", 27.02), At("Tail", 27.0));
        var gaps = new RiderDistances().Gaps([tail, lead, middle]);

        Assert.Equal(["Tail>Middle", "Middle>Lead"], gaps.Select(g => $"{g.From.DisplayName}>{g.To.DisplayName}"));
        Assert.Empty(new RiderDistances().Gaps([lead]));
    }

    [Theory]
    [InlineData(0.01, "< 50 m")]
    [InlineData(0.347, "350 m")]
    [InlineData(0.996, "1.0 km")]
    [InlineData(4.26, "4.3 km")]
    [InlineData(23.4, "23 km")]
    public void Distances_read_naturally(double km, string text) => Assert.Equal(text, new RiderDistance(km, true).Text);

    [Fact]
    public void A_damaged_road_does_not_break_the_page() =>
        Assert.False(new RiderDistances("_p~iF").Between(At("A", 27.0), At("B", 27.01)).ByRoad);
}
