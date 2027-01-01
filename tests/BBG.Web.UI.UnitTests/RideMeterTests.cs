using BBG.Web.UI.Api;
using BBG.Web.UI.Riding;
using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.UnitTests;

public class RideMeterTests
{
    private const double Lat0 = 22.57, Lon0 = 88.36, MetresPerDegree = 111_195;
    private static readonly DateTimeOffset T0 = new(2027, 1, 10, 1, 0, 0, TimeSpan.Zero);

    /// <summary>A phone on a bike going north, one reading a second.</summary>
    private sealed class Bike
    {
        private readonly Random _shake = new(7);
        public RideMeter Meter { get; } = new();
        public DateTimeOffset At = T0;
        public double North, Speed, Altitude = 10, Heading;

        public Bike Ride(int seconds, double toKmh, double climbPerSecond = 0, double turnPerSecond = 0, double noise = 3, bool gps = true)
        {
            var from = Speed;
            for (var s = 1; s <= seconds; s++)
            {
                At = At.AddSeconds(1);
                Speed = from + (toKmh - from) * s / seconds;
                North += Speed / 3.6;
                Altitude += climbPerSecond;
                Heading = (Heading + turnPerSecond + 360) % 360;
                double Shake(double m) => (_shake.NextDouble() - 0.5) * 2 * m;
                if (gps) Meter.Add(new RideFix(At, Lat0 + (North + Shake(noise)) / MetresPerDegree, Lon0 + Shake(noise) / MetresPerDegree, Speed, Heading, 6, Altitude + Shake(6)));
            }
            return this;
        }
    }

    [Fact]
    public void A_ride_adds_up_to_its_distance_and_riding_time()
    {
        var bike = new Bike().Ride(10, 60).Ride(1800, 60).Ride(10, 0).Ride(900, 0).Ride(10, 60).Ride(600, 60);
        var m = bike.Meter;
        Assert.InRange(m.Km, bike.North / 1000 * 0.99, bike.North / 1000 * 1.02);
        Assert.InRange(m.Moving.TotalMinutes, 40, 41.5);
        Assert.InRange(m.AverageKmh, 57, 61);
        Assert.Equal(1, m.Stops);
        Assert.Equal(0, m.FilledKm);
    }

    [Fact]
    public void A_phone_that_lies_still_goes_nowhere()
    {
        var m = new Bike().Ride(3600, 0, noise: 15).Meter;
        Assert.Equal((0, 0), (m.Km, m.Stops));
        Assert.Equal(TimeSpan.Zero, m.Moving);
        Assert.InRange(m.ClimbMetres, 0, 0);
    }

    [Fact]
    public void Red_lights_are_no_stops_and_a_shuffle_at_the_tea_stall_is_one()
    {
        var m = new Bike().Ride(300, 50).Ride(90, 0).Ride(1, 0).Ride(300, 50).Ride(5, 0).Ride(600, 0).Ride(10, 5).Ride(3, 0).Ride(600, 0).Ride(300, 50).Meter;
        Assert.Equal(1, m.Stops);
    }

    [Fact]
    public void Climbs_count_and_a_wavering_height_does_not()
    {
        var flat = new Bike().Ride(3600, 60).Meter;
        Assert.InRange(flat.ClimbMetres, 0, 5);

        var hill = new Bike().Ride(1000, 40, climbPerSecond: 0.8).Ride(500, 40, climbPerSecond: -0.8).Ride(500, 40, climbPerSecond: 0.8).Meter;
        Assert.InRange(hill.ClimbMetres, 1130, 1210);
        Assert.InRange(hill.HighestMetres!.Value, 795, 825);
    }

    [Fact]
    public void Silence_on_the_way_is_filled_with_a_straight_line_and_said_so()
    {
        var bike = new Bike().Ride(300, 60).Ride(600, 60, gps: false).Ride(300, 60);
        Assert.InRange(bike.Meter.Km, bike.North / 1000 * 0.99, bike.North / 1000 * 1.02);
        Assert.InRange(bike.Meter.FilledKm, 9.5, 10.5);
        Assert.InRange(bike.Meter.Moving.TotalMinutes, 19.5, 20.1);
        Assert.InRange(bike.Meter.TopSpeedKmh!.Value, 59, 61); // nothing made up over the gap
        Assert.Equal(0, bike.Meter.Forces.HardMoments);
    }

    [Fact]
    public void Wrong_positions_neither_count_nor_break_the_ride()
    {
        // An old position first, as phones like to give, then a stray one on the way.
        var bike = new Bike();
        bike.Meter.Add(new RideFix(T0, 28.6, 77.2, 0, null, 20, 200));
        bike.Ride(600, 60);
        bike.Meter.Add(new RideFix(bike.At.AddMilliseconds(500), 23.5, 88.36, 60, 0, 10, 10));
        bike.Ride(600, 60);
        Assert.InRange(bike.Meter.Km, bike.North / 1000 * 0.97, bike.North / 1000 * 1.02);
        Assert.InRange(bike.Meter.Line[0].Lat, 22, 23);
        Assert.DoesNotContain((286, 772), bike.Meter.Squares);
    }

    [Fact]
    public void Forces_are_what_the_speed_and_direction_say()
    {
        // 54 to 0 km/h in 3 s is 15 m/s over 3 s: 0.51 g. 90 to 54 in 10 s is 0.1 g.
        var f = new Bike().Ride(30, 90).Ride(60, 90).Ride(10, 54).Ride(20, 54).Ride(3, 0).Ride(5, 0).Meter.Forces;
        Assert.InRange(f.Braking, 0.45, 0.55);
        Assert.InRange(f.Pull, 0.05, 0.12);
        Assert.Equal((1, 90), (f.HardMoments, Math.Round(f.TopSpeedKmh!.Value)));

        // 60 km/h turning 15 degrees a second: 16.7 m/s x 0.262 rad/s = 4.4 m/s2, 0.44 g.
        var bend = new Bike { Heading = 340 }.Ride(60, 60).Ride(6, 60, turnPerSecond: 15).Ride(30, 60).Meter.Forces;
        Assert.InRange(bend.Cornering, 0.42, 0.47);
        Assert.Equal(0, bend.HardMoments);
    }

    [Fact]
    public void One_stray_speed_is_no_record_and_smooth_rides_score_high()
    {
        var bike = new Bike().Ride(20, 60).Ride(1200, 60);
        bike.Meter.Add(new RideFix(bike.At.AddMilliseconds(400), Lat0 + bike.North / MetresPerDegree, Lon0, 190, 0, 6, 10));
        bike.Ride(60, 60);
        Assert.InRange(bike.Meter.TopSpeedKmh!.Value, 59, 61);

        var smooth = new Bike().Ride(20, 60).Ride(1200, 60).Meter;
        Assert.Equal(100, smooth.Forces.Smoothness(smooth.Km));
        var rough = new Bike();
        for (var i = 0; i < 20; i++) rough.Ride(12, 60).Ride(40, 60).Ride(3, 0);
        Assert.InRange(rough.Meter.Forces.Smoothness(rough.Meter.Km)!.Value, 10, 30);
        Assert.Null(new Bike().Ride(60, 60).Meter.Forces.Smoothness(1)); // too short to say
    }

    [Fact]
    public void The_track_survives_being_written_down()
    {
        List<(double, double)> line = [.. Enumerable.Range(0, 20_000).Select(i => (22.5 + i * 0.0001, 88.3 + Math.Sin(i / 40.0) * 0.004))];
        var geometry = RideLine.Encode(line);
        var ends = RiderDistances.Ends(geometry)!.Value;
        Assert.InRange(geometry.Length, 1000, 6000);
        Assert.Equal((22.5, 88.3, 24.4999), (ends.From.Lat, ends.From.Lon, ends.To.Lat), new Near());
    }

    [Fact]
    public void A_shared_track_shows_nothing_near_where_the_ride_began_or_ended()
    {
        // Out from home and back past it, ending 3 km further on.
        List<(double, double)> line = [(22.50, 88.30), (22.60, 88.30), (22.60, 88.31), (22.50, 88.301), (22.47, 88.30)];
        var pieces = RideLine.WithoutEnds(RideLine.Encode(line));
        Assert.Equal(2, pieces.Count);
        Assert.All(pieces.SelectMany(p => p), p =>
        {
            Assert.True(RiderDistances.StraightKm(22.50, 88.30, p[0], p[1]) >= 0.99);
            Assert.True(RiderDistances.StraightKm(22.47, 88.30, p[0], p[1]) >= 0.99);
        });
        Assert.Empty(RideLine.WithoutEnds(RideLine.Encode([(22.5, 88.3), (22.51, 88.3)]))); // too short to show at all
        Assert.Empty(RideLine.WithoutEnds(null));
    }

    private sealed class Near : IEqualityComparer<(double, double, double)>
    {
        public bool Equals((double, double, double) a, (double, double, double) b) =>
            Math.Abs(a.Item1 - b.Item1) < 1e-4 && Math.Abs(a.Item2 - b.Item2) < 1e-4 && Math.Abs(a.Item3 - b.Item3) < 1e-4;
        public int GetHashCode((double, double, double) x) => 0;
    }

    [Fact]
    public void A_picture_shows_what_the_rider_chose_and_nothing_empty()
    {
        var ride = new DayRide(Guid.NewGuid(), "Afternoon ride", T0, T0.AddMinutes(70), 37.6, 57, 0, 0, 12, 5,
            TopSpeedKmh: 78, Braking: 0.31, Pull: 0.22, Cornering: 0.4, Smoothness: 92);
        string[] Labels(DayRide r, bool mine) => [.. RidePictures.Numbers(r, mine).Select(n => n[0])];

        Assert.Equal(["Riding time", "Average", "Top speed", "Smoothness", "Hardest braking", "Hardest cornering", "Hardest pull-away", "New places", "Total time"], Labels(ride, true));
        Assert.Equal(["Riding time", "Average", "New places", "Total time"], Labels(ride, false));
        Assert.Equal(["Riding time", "Average", "Climbed", "Highest point", "New places", "Stops", "Total time"], Labels(ride with { ClimbMetres = 1400, HighestMetres = 3900, Stops = 2 }, false));
        Assert.Equal(9, Labels(ride with { ClimbMetres = 1400, HighestMetres = 3900, Stops = 2 }, true).Length);
    }
}
