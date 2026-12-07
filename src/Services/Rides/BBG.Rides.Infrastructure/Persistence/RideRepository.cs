using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Rides.Infrastructure.Persistence;

internal sealed class RideRepository(RidesDbContext db) : IRideRepository
{
    public Task<Ride?> GetAsync(Guid rideId, CancellationToken cancellationToken) =>
        db.Rides.SingleOrDefaultAsync(r => r.Id == rideId, cancellationToken);

    public void Add(Ride ride) => db.Rides.Add(ride);
}

internal sealed class RidePosterStore(RidesDbContext db) : IRidePosterStore
{
    public void Add(IEnumerable<RidePoster> posters) => db.RidePosters.AddRange(posters);

    // A rare action (a captain replacing or removing a poster), so loading the two rows is fine.
    public async Task RemoveAsync(Guid posterId, CancellationToken cancellationToken) =>
        db.RidePosters.RemoveRange(await db.RidePosters.Where(p => p.PosterId == posterId).ToListAsync(cancellationToken));

    public Task<PosterFileDto?> GetAsync(Guid posterId, PosterVariant variant, CancellationToken cancellationToken) =>
        db.RidePosters.AsNoTracking()
            .Where(p => p.PosterId == posterId && p.Variant == variant)
            .Select(p => new PosterFileDto(p.Data, p.ContentType))
            .SingleOrDefaultAsync(cancellationToken);
}
