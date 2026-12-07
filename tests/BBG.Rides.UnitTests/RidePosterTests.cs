using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using BBG.Rides.Domain;
using BBG.Testing;

namespace BBG.Rides.UnitTests;

public class RidePosterTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 3, 1);
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
    private static readonly byte[] Webp = [.. "RIFF"u8.ToArray(), 0x24, 0, 0, 0, .. "WEBPVP8 "u8.ToArray()];
    private static ImageFile Thumb => new(Jpeg, "image/jpeg");
    private static ImageFile Large => new(Webp, "image/webp");

    private sealed class InMemoryRides : IRideRepository
    {
        public Dictionary<Guid, Ride> Store { get; } = new();
        public Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken) => Task.FromResult(Store.GetValueOrDefault(rideId));
        public void Add(Ride ride) => Store[ride.Id] = ride;
    }

    private sealed class InMemoryPosters : IRidePosterStore
    {
        public List<RidePoster> Stored { get; } = [];
        public void Add(IEnumerable<RidePoster> posters) => Stored.AddRange(posters);
        public Task RemoveAsync(Guid posterId, CancellationToken cancellationToken)
        {
            Stored.RemoveAll(p => p.PosterId == posterId);
            return Task.CompletedTask;
        }
        public Task<PosterFileDto?> GetAsync(Guid posterId, PosterVariant variant, CancellationToken cancellationToken) =>
            Task.FromResult(Stored.Where(p => p.PosterId == posterId && p.Variant == variant).Select(p => new PosterFileDto(p.Data, p.ContentType)).FirstOrDefault());
    }

    private static Ride NewRide() => RideTests.NewRide(capacity: 20);

    [Fact]
    public async Task A_new_poster_replaces_the_old_one_and_its_bytes()
    {
        var rides = new InMemoryRides();
        var posters = new InMemoryPosters();
        var ride = NewRide();
        rides.Add(ride);
        var handler = new SetRidePosterHandler(rides, posters, new CountingUnitOfWork());

        var first = (await handler.HandleAsync(new SetRidePosterCommand(ride.Id, 1080, 1350, Thumb, Large), CancellationToken.None)).Value;
        var second = (await handler.HandleAsync(new SetRidePosterCommand(ride.Id, 1350, 1080, Thumb, Large), CancellationToken.None)).Value;

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal((second.Id, 1350, 1080), (ride.PosterId!.Value, ride.PosterWidth, ride.PosterHeight));
        Assert.All(posters.Stored, p => Assert.Equal(second.Id, p.PosterId));
        Assert.Equal(2, posters.Stored.Count);

        await new RemoveRidePosterHandler(rides, posters, new CountingUnitOfWork()).HandleAsync(new RemoveRidePosterCommand(ride.Id), CancellationToken.None);
        Assert.Null(ride.PosterId);
        Assert.Empty(posters.Stored);
    }

    [Fact]
    public async Task Posters_are_checked_by_their_bytes_and_size()
    {
        var rides = new InMemoryRides();
        var ride = NewRide();
        rides.Add(ride);
        var handler = new SetRidePosterHandler(rides, new InMemoryPosters(), new CountingUnitOfWork());

        Assert.Equal(RideErrors.UnsupportedPoster,
            (await handler.HandleAsync(new SetRidePosterCommand(ride.Id, 1080, 1350, new ImageFile(Jpeg, "image/png"), Large), CancellationToken.None)).Error);
        Assert.Equal(RideErrors.PosterMissing,
            (await handler.HandleAsync(new SetRidePosterCommand(ride.Id, 1080, 1350, new ImageFile([], "image/jpeg"), Large), CancellationToken.None)).Error);
        Assert.Equal(RideErrors.InvalidPosterSize,
            (await handler.HandleAsync(new SetRidePosterCommand(ride.Id, 4000, 1350, Thumb, Large), CancellationToken.None)).Error);
        Assert.Equal(RideErrors.NotFound,
            (await handler.HandleAsync(new SetRidePosterCommand(Guid.NewGuid(), 1080, 1350, Thumb, Large), CancellationToken.None)).Error);
        Assert.Null(ride.PosterId);
    }

    [Fact]
    public void A_cancelled_ride_takes_no_new_poster()
    {
        var ride = NewRide();
        ride.Cancel("Landslide at Kolaghat");
        Assert.Equal(RideErrors.Cancelled, ride.SetPoster(Guid.NewGuid(), 1080, 1350).Error);
    }
}
