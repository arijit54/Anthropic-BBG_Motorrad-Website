using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

internal sealed class MemberRepository(MembersDbContext db) : IMemberRepository
{
    public Task<Member?> GetAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.SingleOrDefaultAsync(m => m.Id == memberId, cancellationToken);

    public Task<bool> ExistsAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AnyAsync(m => m.Id == memberId, cancellationToken);

    public void Add(Member member) => db.Members.Add(member);
}
