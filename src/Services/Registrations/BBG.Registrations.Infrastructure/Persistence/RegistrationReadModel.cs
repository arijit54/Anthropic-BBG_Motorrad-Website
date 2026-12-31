using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Registrations.Infrastructure.Persistence;

internal sealed class RegistrationReadModel(RegistrationsDbContext db) : IRegistrationReadModel
{
    public Task<RegistrationDto?> GetForMemberAsync(Guid registrationId, Guid memberId, CancellationToken cancellationToken) =>
        db.Registrations.AsNoTracking()
            .Where(r => r.Id == registrationId && r.MemberId == memberId)
            .Select(r => new RegistrationDto(r.Id, r.RideId, r.RideTitle, r.RideStartsAt, r.Status.ToString(), r.StatusReason, r.SubmittedAt, r.WaitlistPosition))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RegistrationDto>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        await db.Registrations.AsNoTracking()
            .Where(r => r.MemberId == memberId)
            .OrderByDescending(r => r.RideStartsAt)
            .Select(r => new RegistrationDto(r.Id, r.RideId, r.RideTitle, r.RideStartsAt, r.Status.ToString(), r.StatusReason, r.SubmittedAt, r.WaitlistPosition))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListConfirmedMemberIdsAsync(Guid rideId, CancellationToken cancellationToken) =>
        await db.Registrations.AsNoTracking()
            .Where(r => r.RideId == rideId && r.Status == RegistrationStatus.Confirmed)
            .Select(r => r.MemberId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RidesJoined>> CountRidesJoinedAsync(DateTimeOffset? from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var ridden = db.Registrations.AsNoTracking().Where(r => r.Status == RegistrationStatus.Confirmed && r.RideStartsAt < until);
        if (from is { } start) ridden = ridden.Where(r => r.RideStartsAt >= start);
        return await ridden.GroupBy(r => r.MemberId).Select(g => new RidesJoined(g.Key, g.Select(r => r.RideId).Distinct().Count())).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RosterEntry>> ListActiveForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        await db.Registrations.AsNoTracking()
            .Where(r => r.RideId == rideId
                && (r.Status == RegistrationStatus.Confirmed || r.Status == RegistrationStatus.Pending || r.Status == RegistrationStatus.Waitlisted))
            .Select(r => new RosterEntry(r.MemberId, r.Status, r.WaitlistPosition, r.SubmittedAt))
            .ToListAsync(cancellationToken);
}
