using BBG.Members.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

internal sealed class MemberReadModel(MembersDbContext db) : IMemberReadModel
{
    public Task<MemberProfileDto?> GetProfileAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => new MemberProfileDto(
                m.Id, m.Email, m.FullName, m.PhoneNumber, m.City, m.JoinedAt,
                m.Motorcycles.Select(b => new MotorcycleDto(b.Id, b.Make, b.Model, b.Year, b.RegistrationNumber)).ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<MemberContactDto?> GetContactAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => new MemberContactDto(m.Id, m.FullName, m.Email, m.PhoneNumber))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<Page<MemberContactDto>> ListContactsAsync(int pageNumber, int pageSize, CancellationToken cancellationToken)
    {
        var rows = await db.Members.AsNoTracking()
            .OrderBy(m => m.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(m => new MemberContactDto(m.Id, m.FullName, m.Email, m.PhoneNumber))
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        return new Page<MemberContactDto>(hasMore ? rows[..pageSize] : rows, pageNumber, pageSize, hasMore);
    }
}
