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
            r.Stops.Select(s => new RouteStopDto(s.Name, s.Latitude, s.Longitude, s.Kind)).ToList(),
            r.DurationMinutes, r.RouteGeometry, r.RouteSource.ToString(),
            r.Category.ToString(), r.EndsAt, r.IsFeatured, r.WaitlistCount, Poster(r));
    }

    public async Task<IReadOnlyList<RideSummaryDto>> ListUpcomingAsync(DateTimeOffset from, int take, CancellationToken cancellationToken)
    {
        var rides = await db.Rides.AsNoTracking()
            .Where(r => r.StartsAt >= from && r.Status == RideStatus.Scheduled)
            .OrderBy(r => r.StartsAt)
            .Take(take)
            .ToListAsync(cancellationToken);
        return rides.Select(r => new RideSummaryDto(
                r.Id, r.Title, r.MeetingPoint, r.Destination, r.StartsAt, r.DistanceKm,
                r.Difficulty.ToString(), r.Status.ToString(), r.Capacity, r.SeatsAvailable,
                r.Category.ToString(), r.EndsAt, r.IsFeatured,
                // The places in between, for "KOLKATA → NAMCHI → PELLING → GANGTOK".
                r.Stops.Skip(1).SkipLast(1).Select(s => s.Name).ToList(),
                r.WaitlistCount, Poster(r)))
            .ToList();
    }

    private static PosterDto? Poster(Ride r) => r.PosterId is { } id ? new PosterDto(id, r.PosterWidth, r.PosterHeight) : null;
}
