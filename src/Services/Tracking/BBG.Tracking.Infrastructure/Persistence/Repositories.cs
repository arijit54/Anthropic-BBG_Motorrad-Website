using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Tracking.Infrastructure.Persistence;

internal sealed class RideSessionRepository(TrackingDbContext db) : IRideSessionRepository
{
    public Task<RideSession?> GetAsync(Guid rideId, CancellationToken cancellationToken) =>
        db.Sessions.SingleOrDefaultAsync(s => s.RideId == rideId, cancellationToken);

    public void Add(RideSession session) => db.Sessions.Add(session);
}

internal sealed class RiderPositionRepository(TrackingDbContext db) : IRiderPositionRepository
{
    public Task<RiderPosition?> GetAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken) =>
        db.Positions.SingleOrDefaultAsync(p => p.RideId == rideId && p.MemberId == memberId, cancellationToken);

    public async Task<IReadOnlyList<RiderPosition>> ListForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        await db.Positions.AsNoTracking().Where(p => p.RideId == rideId).OrderBy(p => p.DisplayName).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RiderPosition>> ListSilentOnLiveRidesAsync(DateTimeOffset heardAfter, DateTimeOffset heardBefore, CancellationToken cancellationToken) =>
        await db.Positions
            .Where(p => p.ReceivedAt > heardAfter && p.ReceivedAt <= heardBefore && p.SharingStoppedAt == null && p.OverdueSince == null)
            .Where(p => db.Sessions.Any(s => s.RideId == p.RideId && s.Status == SessionStatus.Live))
            .OrderBy(p => p.ReceivedAt)
            .ToListAsync(cancellationToken);

    public void Add(RiderPosition position) => db.Positions.Add(position);

    /// <summary>Marks the ride's positions deleted; they go in the same transaction as the session change.</summary>
    public async Task DeleteForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        db.Positions.RemoveRange(await db.Positions.Where(p => p.RideId == rideId).ToListAsync(cancellationToken));
}

internal sealed class SosAlertRepository(TrackingDbContext db) : ISosAlertRepository
{
    public Task<SosAlert?> GetAsync(Guid alertId, CancellationToken cancellationToken) =>
        db.Alerts.SingleOrDefaultAsync(a => a.Id == alertId, cancellationToken);

    public Task<SosAlert?> FindUnresolvedAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken) =>
        db.Alerts.SingleOrDefaultAsync(a => a.RideId == rideId && a.MemberId == memberId && a.Status != SosStatus.Resolved, cancellationToken);

    public async Task<IReadOnlyList<SosAlert>> ListUnresolvedForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        await db.Alerts.AsNoTracking()
            .Where(a => a.RideId == rideId && a.Status != SosStatus.Resolved)
            .OrderBy(a => a.RaisedAt)
            .ToListAsync(cancellationToken);

    public void Add(SosAlert alert) => db.Alerts.Add(alert);
}

internal sealed class RiderOutRepository(TrackingDbContext db) : IRiderOutRepository
{
    public Task<RiderOut?> GetAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.RidersOut.SingleOrDefaultAsync(r => r.MemberId == memberId, cancellationToken);

    public async Task<IReadOnlyList<RiderOut>> ListHeardSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        await db.RidersOut.AsNoTracking().Where(r => r.ReceivedAt > since).OrderBy(r => r.DisplayName).ToListAsync(cancellationToken);

    public void Add(RiderOut rider) => db.RidersOut.Add(rider);

    public Task DeleteAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.RidersOut.Where(r => r.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteSilentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        db.RidersOut.Where(r => r.ReceivedAt <= since).ExecuteDeleteAsync(cancellationToken);
}
