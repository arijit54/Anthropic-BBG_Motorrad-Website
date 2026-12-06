using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Rides.Infrastructure.Persistence;

internal sealed class RideReadModel(RidesDbContext db) : IRideReadModel
{
    public async Task<RideDetailsDto?> GetAsync(Guid rideId, CancellationToken cancellationToken)
    {
        var r = await db.Rides.AsNoTracking().SingleOrDefaultAsync(x => x.Id == rideId, cancellationToken);
        return r is null ? null : new RideDetailsDto(
            r.Id, r.Title, r.Description, r.MeetingPoint, r.Destination, r.StartsAt, r.DistanceKm,
            r.Difficulty.ToString(), r.Status.ToString(), r.CancellationReason,
            r.Capacity, r.SeatsAvailable, r.CaptainId,
            r.Stops.Select(s => new RouteStopDto(s.Name, s.Latitude, s.Longitude)).ToList(),
            r.DurationMinutes, r.RouteGeometry, r.RouteSource.ToString());
    }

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
