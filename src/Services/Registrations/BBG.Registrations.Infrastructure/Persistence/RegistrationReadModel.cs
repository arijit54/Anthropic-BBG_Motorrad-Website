using BBG.Registrations.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Registrations.Infrastructure.Persistence;

internal sealed class RegistrationReadModel(RegistrationsDbContext db) : IRegistrationReadModel
{
    public Task<RegistrationDto?> GetForMemberAsync(Guid registrationId, Guid memberId, CancellationToken cancellationToken) =>
        db.Registrations.AsNoTracking()
            .Where(r => r.Id == registrationId && r.MemberId == memberId)
            .Select(r => new RegistrationDto(r.Id, r.RideId, r.RideTitle, r.RideStartsAt, r.Status.ToString(), r.StatusReason, r.SubmittedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RegistrationDto>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        await db.Registrations.AsNoTracking()
            .Where(r => r.MemberId == memberId)
            .OrderByDescending(r => r.RideStartsAt)
            .Select(r => new RegistrationDto(r.Id, r.RideId, r.RideTitle, r.RideStartsAt, r.Status.ToString(), r.StatusReason, r.SubmittedAt))
            .ToListAsync(cancellationToken);
}
