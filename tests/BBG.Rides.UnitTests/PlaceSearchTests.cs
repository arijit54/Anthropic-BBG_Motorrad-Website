using System.Net;
using System.Text.Json;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using BBG.Rides.Infrastructure.Maps;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.Rides.UnitTests;

public class PlaceSearchTests
{
    private sealed class FakeDirectory : IPlaceDirectory
    {
        public List<string> Searched { get; } = [];
        public Func<string, IReadOnlyList<PlaceDto>> Answer { get; set; } = _ => [];
        public Task<IReadOnlyList<PlaceDto>> SearchAsync(string text, double? lat, double? lon, CancellationToken ct)
        {
            Searched.Add(text);
            return Task.FromResult(Answer(text));
        }
        public Task<PlaceDto?> ReverseAsync(double lat, double lon, CancellationToken ct) =>
            Task.FromResult<PlaceDto?>(new PlaceDto("Esplanade", "Esplanade, Kolkata", lat, lon));
    }

    private sealed class FakeLinks(Uri? expandsTo) : IMapLinkResolver
    {
        public Task<Uri?> ExpandAsync(Uri shortLink, CancellationToken ct) => Task.FromResult(expandsTo);
    }

    private static async Task<IReadOnlyList<PlaceDto>> Search(string text, FakeDirectory? places = null, Uri? expandsTo = null) =>
        (await new SearchPlacesHandler(places ?? new FakeDirectory(), new FakeLinks(expandsTo))
            .HandleAsync(new SearchPlacesQuery(text, 22.57, 88.36), CancellationToken.None)).Value!;

    [Theory]
    [InlineData("22.5726, 88.3639", 22.5726, 88.3639)]
    [InlineData("22.5726 88.3639", 22.5726, 88.3639)]
    [InlineData("22.5726° N, 88.3639° E", 22.5726, 88.3639)]
    [InlineData("33.8688 S, 151.2093 E", -33.8688, 151.2093)]
    public void Coordinates_are_read(string text, double lat, double lon)
    {
        Assert.True(MapLinks.TryCoordinates(text, out var a, out var b));
        Assert.Equal(lat, a, 6);
        Assert.Equal(lon, b, 6);
    }

    [Theory]
    [InlineData("NH 16 dhaba")]
    [InlineData("22, 88")]          // whole numbers look like a name, not a position
    [InlineData("95.1, 88.3")]      // no such latitude
    public void Other_text_is_not_coordinates(string text) => Assert.False(MapLinks.TryCoordinates(text, out _, out _));

    [Fact]
    public void A_place_link_gives_the_place_pin_not_the_map_centre()
    {
        var pin = MapLinks.Parse(new Uri("https://www.google.com/maps/place/Victoria+Memorial,+Queens+Way,+Kolkata/@22.5448082,88.3403691,17z/data=!3m1!4b1!4m6!3m5!1s0x3a02771346ae4c27:0x1!8m2!3d22.5448033!4d88.3425578!16z?entry=ttu"))!;
        Assert.Equal(22.5448033, pin.Latitude!.Value, 6);
        Assert.Equal(88.3425578, pin.Longitude!.Value, 6);
        Assert.Equal("Victoria Memorial", pin.Name);
        Assert.Equal("Victoria Memorial, Queens Way, Kolkata", pin.Address);
    }

    [Theory]
    [InlineData("https://maps.google.com/?q=22.5726,88.3639")]
    [InlineData("https://www.google.com/maps/search/?api=1&query=22.5726%2C88.3639")]
    [InlineData("https://www.google.co.in/maps/@22.5726,88.3639,15z")]
    [InlineData("https://www.google.com/maps/dir/?api=1&destination=22.5726,88.3639")]
    public void Other_google_links_give_their_position(string link)
    {
        var pin = MapLinks.Parse(new Uri(link))!;
        Assert.Equal(22.5726, pin.Latitude!.Value, 4);
        Assert.Equal(88.3639, pin.Longitude!.Value, 4);
    }

    [Fact]
    public void A_shared_link_without_a_position_gives_the_name()
    {
        var pin = MapLinks.Parse(new Uri("https://maps.google.com/?q=Mondal+Dhaba,+NH16,+Kolaghat,+West+Bengal&ftid=0x3a0:0x1"))!;
        Assert.False(pin.HasPosition);
        Assert.Equal("Mondal Dhaba", pin.Name);
    }

    [Theory]
    [InlineData("https://example.com/maps/@22.5,88.3,15z")]
    [InlineData("https://www.google.com/search?q=dhaba")]
    [InlineData("https://google.evil.com/maps/@22.5,88.3,15z")]
    public void Links_that_are_not_google_maps_are_ignored(string link) => Assert.Null(MapLinks.Parse(new Uri(link)));

    [Fact]
    public async Task Pasted_coordinates_become_one_named_place()
    {
        var places = new FakeDirectory();
        var found = await Search("22.5726, 88.3639", places);
        var place = Assert.Single(found);
        Assert.Equal("Esplanade", place.Name);
        Assert.Equal(22.5726, place.Latitude, 6);
        Assert.Empty(places.Searched);
    }

    [Fact]
    public async Task A_short_link_is_expanded_and_keeps_googles_name()
    {
        var found = await Search("https://maps.app.goo.gl/AbCd123",
            expandsTo: new Uri("https://www.google.com/maps/place/Mondal+Dhaba/@22.4,87.9,17z/data=!3d22.4001!4d87.8702"));
        var place = Assert.Single(found);
        Assert.Equal("Mondal Dhaba", place.Name);
        Assert.Equal(87.8702, place.Longitude, 6);
    }

    [Theory]
    [InlineData("The Barfung Retreat https://maps.app.goo.gl/h6XMy2UkpeiZWPBp9")]
    [InlineData("The Barfung Retreat\nRavangla, Sikkim\nhttps://maps.app.goo.gl/h6XMy2UkpeiZWPBp9?g_st=aw")]
    [InlineData("  https://maps.app.goo.gl/h6XMy2UkpeiZWPBp9.  ")]
    public async Task A_link_pasted_with_other_text_is_still_used(string pasted)
    {
        var found = await Search(pasted, expandsTo: new Uri("https://www.google.com/maps/place/The+Barfung+Retreat/data=!3d27.3001!4d88.3702"));
        Assert.Equal("The Barfung Retreat", Assert.Single(found).Name);
    }

    [Fact]
    public async Task A_short_link_that_cannot_be_expanded_finds_nothing() =>
        Assert.Empty(await Search("https://maps.app.goo.gl/AbCd123", expandsTo: null));

    [Fact]
    public async Task A_link_with_only_a_name_searches_the_name_then_the_whole_address()
    {
        var places = new FakeDirectory { Answer = t => t.Contains("Kolaghat") ? [new PlaceDto("Mondal Dhaba", "", 22.4, 87.87)] : [] };
        var found = await Search("https://maps.google.com/?q=Mondal+Dhaba,+NH16,+Kolaghat&ftid=0x1", places);
        Assert.Single(found);
        Assert.Equal(["Mondal Dhaba", "Mondal Dhaba, NH16, Kolaghat"], places.Searched);
    }

    [Fact]
    public async Task A_name_is_searched_in_the_directory()
    {
        var places = new FakeDirectory();
        await Search("haldiram kolkata", places);
        Assert.Equal(["haldiram kolkata"], places.Searched);
    }

    [Fact]
    public void Merging_alternates_the_two_directories_and_drops_duplicates()
    {
        PlaceDto P(string name, double lat, double lon) => new(name, "", lat, lon);
        var photon = new[] { P("Haldiram's", 22.5500, 88.3500), P("Haldiram's Prabhuji", 22.6000, 88.4000) };
        var nominatim = new[] { P("Haldiram's", 22.5520, 88.3510), P("Haldiram Bhujiawala", 22.5000, 88.3000), P("Haldiram's Prabhuji", 22.60001, 88.40001) };

        var merged = CombinedPlaceDirectory.Merge(photon, nominatim);

        Assert.Equal(["Haldiram's", "Haldiram's Prabhuji", "Haldiram Bhujiawala"], merged.Select(p => p.Name));
    }

    [Fact]
    public async Task Photon_answers_become_places_and_other_countries_are_dropped()
    {
        const string json = """
        {"features":[
          {"geometry":{"coordinates":[87.8702,22.4001]},"properties":{"name":"Mondal Dhaba","street":"NH16","city":"Kolaghat","state":"West Bengal","country":"India","countrycode":"IN"}},
          {"geometry":{"coordinates":[90.4,23.8]},"properties":{"name":"Dhaka Dhaba","country":"Bangladesh","countrycode":"BD"}},
          {"geometry":{"coordinates":[88.3,22.5]},"properties":{"countrycode":"IN"}}
        ]}
        """;
        var directory = new PhotonPlaceDirectory(new HttpClient(new Canned(json)), new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()),
            Microsoft.Extensions.Options.Options.Create(new MapsOptions { CountryCodes = "in" }), NullLogger<PhotonPlaceDirectory>.Instance);

        var found = await directory.SearchAsync("mondal dhaba", 22.5, 88.3, CancellationToken.None);

        var place = Assert.Single(found);
        Assert.Equal("Mondal Dhaba", place.Name);
        Assert.Equal("Mondal Dhaba, NH16, Kolaghat, West Bengal, India", place.Address);
        Assert.Equal(22.4001, place.Latitude, 6);
    }

    [Fact]
    public async Task Short_links_are_followed_only_through_google()
    {
        var hops = new Queue<(HttpStatusCode, string?)>([(HttpStatusCode.Found, "https://evil.example.com/maps/@1.0,2.0,3z")]);
        var resolver = new GoogleMapLinkResolver(new HttpClient(new Redirects(hops)), new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()), NullLogger<GoogleMapLinkResolver>.Instance);
        Assert.Null(await resolver.ExpandAsync(new Uri("https://maps.app.goo.gl/x"), CancellationToken.None));

        hops = new Queue<(HttpStatusCode, string?)>([(HttpStatusCode.Found, "https://www.google.com/maps/place/X/@22.5,88.3,17z")]);
        resolver = new GoogleMapLinkResolver(new HttpClient(new Redirects(hops)), new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()), NullLogger<GoogleMapLinkResolver>.Instance);
        Assert.Equal("www.google.com", (await resolver.ExpandAsync(new Uri("https://maps.app.goo.gl/x"), CancellationToken.None))!.Host);
    }

    private sealed class Canned(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });
    }

    private sealed class Redirects(Queue<(HttpStatusCode Status, string? Location)> hops) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var (status, location) = hops.Dequeue();
            var response = new HttpResponseMessage(status);
            if (location is not null) response.Headers.Location = new Uri(location);
            return Task.FromResult(response);
        }
    }
}
