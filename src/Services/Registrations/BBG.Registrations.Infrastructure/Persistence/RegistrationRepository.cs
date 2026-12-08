using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Registrations.Infrastructure.Persistence;

internal sealed class RegistrationRepository(RegistrationsDbContext db) : IRegistrationRepository
{
    private static readonly RegistrationStatus[] ActiveStatuses = [RegistrationStatus.Pending, RegistrationStatus.Waitlisted, RegistrationStatus.Confirmed];

    public Task<RideRegistration?> GetAsync(Guid registrationId, CancellationToken cancellationToken) =>
        db.Registrations.SingleOrDefaultAsync(r => r.Id == registrationId, cancellationToken);

    public Task<bool> HasActiveRegistrationAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken) =>
        db.Registrations.AnyAsync(r => r.RideId == rideId && r.MemberId == memberId && ActiveStatuses.Contains(r.Status), cancellationToken);

    public async Task<IReadOnlyList<RideRegistration>> ListActiveForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        await db.Registrations.Where(r => r.RideId == rideId && ActiveStatuses.Contains(r.Status)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RideRegistration>> ListActiveForMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        await db.Registrations.Where(r => r.MemberId == memberId && ActiveStatuses.Contains(r.Status)).ToListAsync(cancellationToken);

    public void Add(RideRegistration registration) => db.Registrations.Add(registration);
}
