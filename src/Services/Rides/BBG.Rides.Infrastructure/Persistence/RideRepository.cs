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
