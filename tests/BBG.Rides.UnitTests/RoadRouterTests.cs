using System.Net;
using BBG.Rides.Domain;
using BBG.Rides.Infrastructure.Maps;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.Rides.UnitTests;

[Collection("road routers")] // the routers' rest times are shared
public class RoadRouterTests
{
    private const string Osrm = "https://osrm-demo.test/", Fossgis = "https://fossgis.test/routed-car/", Valhalla = "https://valhalla.test/";

    private static readonly RouteStop[] Stops =
    [
        RouteStop.Create("Kolkata", 22.5726, 88.3639).Value,
        RouteStop.Create("The Barfung Retreat", 27.3, 88.37).Value,
    ];

    private const string OsrmOk = """{"code":"Ok","routes":[{"distance":680000,"duration":54000,"geometry":"_p~iF~ps|U_ulLnnqC","legs":[{"distance":680000}]}]}""";
    // Two legs, precision 6, sharing the middle point.
    private static readonly string ValhallaOk =
        "{\"trip\":{\"summary\":{\"length\":702.5,\"time\":57600},\"legs\":[" +
        "{\"shape\":\"" + Escape(Polyline.Encode([(22.5726, 88.3639), (24.0, 88.2)], 6)) + "\",\"summary\":{\"length\":400}}," +
        "{\"shape\":\"" + Escape(Polyline.Encode([(24.0, 88.2), (27.3, 88.37)], 6)) + "\",\"summary\":{\"length\":302.5}}]}}";

    private static string Escape(string s) => System.Text.Json.JsonEncodedText.Encode(s).ToString();

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan by) => now += by;
    }

    private sealed class Servers(Dictionary<string, Func<HttpResponseMessage>> answers) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Asked.Add(url);
            var answer = answers.FirstOrDefault(a => url.StartsWith(a.Key, StringComparison.Ordinal)).Value;
            return Task.FromResult(answer?.Invoke() ?? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private static (FallbackRoadRouter Router, Servers Servers, FakeTimeProvider Clock) Build(Dictionary<string, Func<HttpResponseMessage>> answers)
    {
        FallbackRoadRouter.ForgetFailures();
        var servers = new Servers(answers);
        var http = new HttpClient(servers);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-08T10:00:00Z"));
        var options = Options.Create(new MapsOptions { OsrmBaseUrl = Osrm, OsrmFallbackBaseUrls = Fossgis, ValhallaBaseUrl = Valhalla });
        var router = new FallbackRoadRouter(new OsrmRoadRouter(http, cache, NullLogger<OsrmRoadRouter>.Instance),
            new ValhallaRoadRouter(http, cache, NullLogger<ValhallaRoadRouter>.Instance), options, clock);
        return (router, servers, clock);
    }

    [Fact]
    public void Polylines_decode_googles_example_and_encode_back()
    {
        var points = Polyline.Decode("_p~iF~ps|U_ulLnnqC_mqNvxq`@", 5);
        Assert.Equal([(38.5, -120.2), (40.7, -120.95), (43.252, -126.453)], points);
        Assert.Equal("_p~iF~ps|U_ulLnnqC_mqNvxq`@", Polyline.Encode(points));
    }

    [Fact]
    public void Thinning_keeps_a_hairpin_and_drops_points_along_a_straight_road()
    {
        // A straight road with points every ~11 m, then a hairpin 40 m wide.
        var road = Enumerable.Range(0, 100).Select(i => (27.3, 88.30 + i * 0.0001)).ToList();
        road.Add((27.3004, 88.3099));
        road.Add((27.3004, 88.3090));

        var thin = Polyline.Simplify(road, 5);

        Assert.Equal([(27.3, 88.30), (27.3, 88.3099), (27.3004, 88.3099), (27.3004, 88.3090)],
            thin.Select(p => (Math.Round(p.Lat, 6), Math.Round(p.Lon, 6))));
    }

    [Fact]
    public void A_very_long_winding_route_is_thinned_to_fit_the_stored_line()
    {
        // ~1,700 km of road with a bend every few metres: far too long as is.
        var points = Enumerable.Range(0, 400_000)
            .Select(i => (22.5 + i * 0.0000125, 88.3 + Math.Sin(i / 20.0) * 0.002)).ToList();
        Assert.True(Polyline.Encode(points).Length > RideRoute.MaxGeometryLength);

        var fitted = Polyline.Fit(points, OsrmRoadRouter.MaxGeometryLength);

        Assert.InRange(fitted.Length, 1, OsrmRoadRouter.MaxGeometryLength);
        var back = Polyline.Decode(fitted, 5);
        Assert.Equal(points[0], back[0]);
        Assert.Equal((Math.Round(points[^1].Item1, 5), Math.Round(points[^1].Item2, 5)), (Math.Round(back[^1].Lat, 5), Math.Round(back[^1].Lon, 5)));
    }

    [Fact]
    public async Task The_full_road_line_is_asked_for()
    {
        var (router, servers, _) = Build(new() { [Osrm] = () => Json(OsrmOk) });
        await router.RouteAsync(Stops, CancellationToken.None);
        Assert.Contains("overview=full", servers.Asked[0]);
    }

    [Fact]
    public async Task The_first_router_that_answers_gives_the_road_route()
    {
        var (router, servers, _) = Build(new() { [Osrm] = () => new HttpResponseMessage(HttpStatusCode.TooManyRequests), [Fossgis] = () => Json(OsrmOk) });

        var road = await router.RouteAsync(Stops, CancellationToken.None);

        Assert.NotNull(road);
        Assert.Equal(680, road.DistanceKm);
        Assert.Equal(900, road.DurationMinutes);
        Assert.Equal(2, servers.Asked.Count);
        Assert.StartsWith(Fossgis + "route/v1/driving/88.3639,22.5726;88.37,27.3", servers.Asked[1]);
    }

    [Fact]
    public async Task Valhalla_is_the_last_resort_and_its_legs_become_one_line()
    {
        var (router, _, _) = Build(new() { [Valhalla] = () => Json(ValhallaOk) });

        var road = await router.RouteAsync(Stops, CancellationToken.None);

        Assert.NotNull(road);
        Assert.Equal(702.5, road.DistanceKm);
        Assert.Equal(960, road.DurationMinutes);
        Assert.Equal([400, 302.5], road.LegsKm);
        Assert.Equal([(22.5726, 88.3639), (24.0, 88.2), (27.3, 88.37)], Polyline.Decode(road.Geometry!, 5)); // the shared point once
    }

    [Fact]
    public async Task No_router_answering_means_straight_lines()
    {
        var (router, servers, _) = Build(new());
        Assert.Null(await router.RouteAsync(Stops, CancellationToken.None));
        Assert.Equal(3, servers.Asked.Count);
    }

    [Fact]
    public async Task A_router_that_failed_is_asked_last_for_a_while()
    {
        var osrmUp = false;
        var (router, servers, clock) = Build(new()
        {
            [Osrm] = () => osrmUp ? Json(OsrmOk) : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            [Fossgis] = () => Json(OsrmOk),
        });
        await router.RouteAsync(Stops, CancellationToken.None);          // the demo server fails, FOSSGIS answers

        servers.Asked.Clear();
        var other = new[] { Stops[0], RouteStop.Create("Siliguri", 26.7271, 88.3953).Value };
        await router.RouteAsync(other, CancellationToken.None);
        Assert.StartsWith(Fossgis, servers.Asked[0]);                     // the demo server rests

        osrmUp = true;
        clock.Advance(TimeSpan.FromMinutes(6));
        servers.Asked.Clear();
        await router.RouteAsync([other[1], Stops[1]], CancellationToken.None);
        Assert.StartsWith(Osrm, servers.Asked[0]);                        // and is first again after its rest
    }

    [Fact]
    public async Task A_route_with_many_stops_is_measured_in_sections_and_joined()
    {
        // 32 stops due north, 0.1° apart. The server answers each section with a straight road through its own stops.
        var stops = Enumerable.Range(0, 32).Select(i => RouteStop.Create($"S{i}", 20 + i * 0.1, 88).Value).ToList();
        var sizes = new List<int>();
        var http = new HttpClient(new Sections(points =>
        {
            sizes.Add(points.Count);
            var legs = string.Join(',', Enumerable.Repeat("{\"distance\":11000}", points.Count - 1));
            return Json($$"""{"code":"Ok","routes":[{"distance":{{(points.Count - 1) * 11000}},"duration":{{(points.Count - 1) * 600}},"geometry":"{{Escape(Polyline.Encode(points))}}","legs":[{{legs}}]}]}""");
        }));
        FallbackRoadRouter.ForgetFailures();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var router = new FallbackRoadRouter(new OsrmRoadRouter(http, cache, NullLogger<OsrmRoadRouter>.Instance),
            new ValhallaRoadRouter(http, cache, NullLogger<ValhallaRoadRouter>.Instance),
            Options.Create(new MapsOptions { OsrmBaseUrl = Osrm, OsrmFallbackBaseUrls = "", ValhallaBaseUrl = "" }), new FakeTimeProvider(DateTimeOffset.UnixEpoch));

        var road = (await router.RouteAsync(stops, CancellationToken.None))!;

        Assert.Equal([15, 15, 4], sizes); // 14 + 14 + 3 legs
        Assert.Equal(341, road.DistanceKm, 3);
        Assert.Equal(310, road.DurationMinutes);
        Assert.Equal(31, road.LegsKm.Count);
        Assert.Equal(stops.Select(s => (s.Latitude, s.Longitude)), Polyline.Decode(road.Geometry!, 5)); // every stop once, in order

        // Moving the last stop asks about the last section only.
        stops[^1] = RouteStop.Create("Elsewhere", 23.2, 88.1).Value;
        await router.RouteAsync(stops, CancellationToken.None);
        Assert.Equal([15, 15, 4, 4], sizes);
    }

    private sealed class Sections(Func<List<(double Lat, double Lon)>, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(answer(request.RequestUri!.AbsolutePath.Split('/')[^1].Split(';').Select(p => p.Split(','))
                .Select(p => (double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture))).ToList()));
    }
}
