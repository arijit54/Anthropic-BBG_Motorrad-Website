using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Rides.Infrastructure.Persistence;

internal sealed class RideReadModel(RidesDbContext db) : IRideReadModel
{
    public Task<RideDetailsDto?> GetAsync(Guid rideId, CancellationToken cancellationToken) =>
        db.Rides.AsNoTracking()
            .Where(r => r.Id == rideId)
            .Select(r => new RideDetailsDto(
                r.Id, r.Title, r.Description, r.MeetingPoint, r.Destination, r.StartsAt, r.DistanceKm,
                r.Difficulty.ToString(), r.Status.ToString(), r.CancellationReason,
                r.Capacity, r.Capacity - r.ReservedSeats, r.CaptainId))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RideSummaryDto>> ListUpcomingAsync(DateTimeOffset from, int take, CancellationToken cancellationToken) =>
        await db.Rides.AsNoTracking()
            .Where(r => r.StartsAt >= from && r.Status == RideStatus.Scheduled)
            .OrderBy(r => r.StartsAt)
            .Take(take)
            .Select(r => new RideSummaryDto(
                r.Id, r.Title, r.MeetingPoint, r.Destination, r.StartsAt, r.DistanceKm,
                r.Difficulty.ToString(), r.Status.ToString(), r.Capacity, r.Capacity - r.ReservedSeats))
            .ToListAsync(cancellationToken);
}
