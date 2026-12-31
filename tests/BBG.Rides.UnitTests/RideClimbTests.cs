using System.Net;
using BBG.Rides.Infrastructure.Maps;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace BBG.Rides.UnitTests;

public class RideClimbTests
{
    // A real tile: the hills by Zuluk, East Sikkim (zoom 12, column 3058, row 1725).
    private static readonly byte[] Zuluk = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "terrain-zuluk.png"));

    [Theory]
    [InlineData(0, 0, 2657)]
    [InlineData(100, 37, 3758)]
    [InlineData(200, 150, 2011)]
    [InlineData(255, 255, 2168)]
    public void Reads_heights_from_a_terrain_tile(int x, int y, double metres) =>
        Assert.Equal(metres, TerrainTile.Read(Zuluk).At(x + 0.5, y + 0.5), 1);

    [Fact]
    public void Refuses_what_is_not_a_terrain_tile()
    {
        Assert.Throws<InvalidDataException>(() => TerrainTile.Read("<html>no</html>"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => TerrainTile.Read(Zuluk[..5000]));
    }

    [Fact]
    public void Small_bumps_are_not_climbing()
    {
        Assert.Equal((0, 0), TerrainRoadHeights.Climb([100, 108, 99, 110, 100]));
        Assert.Equal((500, 300), TerrainRoadHeights.Climb([100, 350, 345, 600, 300]));
    }

    [Fact]
    public async Task Gives_the_hills_along_a_road_and_remembers_them()
    {
        var server = new Tiles(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zuluk) });
        var heights = Heights(server);
        var road = Polyline.Encode([(27.245, 88.775), (27.255, 88.80), (27.26, 88.84)]);

        var climb = await heights.AlongAsync(road, CancellationToken.None);
        Assert.NotNull(climb);
        Assert.Equal(0, climb.Points[0][0]);
        Assert.InRange(climb.Points[^1][0], 6, 8);
        Assert.All(climb.Points, p => Assert.InRange(p[1], 1500, 4500));
        Assert.InRange(climb.Points.Count, 50, 2000);
        Assert.True(climb.UpMetres + climb.DownMetres > 100);

        var asked = server.Asked;
        await heights.AlongAsync(road, CancellationToken.None);
        Assert.Equal(asked, server.Asked);
    }

    [Fact]
    public async Task A_very_long_road_needs_few_tiles_and_a_short_answer()
    {
        var server = new Tiles(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zuluk) });
        var climb = await Heights(server).AlongAsync(Polyline.Encode([(8.1, 77.5), (22.5, 88.3), (34.1, 77.6)]), CancellationToken.None);
        Assert.NotNull(climb);
        Assert.InRange(server.Asked, 1, 150);
        Assert.True(climb.Points.Count <= 2002);
    }

    [Fact]
    public async Task No_heights_when_the_server_fails()
    {
        var road = Polyline.Encode([(27.245, 88.775), (27.255, 88.80)]);
        Assert.Null(await Heights(new Tiles(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))).AlongAsync(road, CancellationToken.None));
        Assert.Null(await Heights(new Tiles(() => throw new HttpRequestException("down"))).AlongAsync(road, CancellationToken.None));
    }

    private static TerrainRoadHeights Heights(HttpMessageHandler server) => new(new HttpClient(server),
        new MemoryCache(new MemoryCacheOptions()), Options.Create(new MapsOptions()), NullLogger<TerrainRoadHeights>.Instance);

    private sealed class Tiles(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        private int _asked;
        public int Asked => _asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _asked);
            return Task.FromResult(answer());
        }
    }
}
