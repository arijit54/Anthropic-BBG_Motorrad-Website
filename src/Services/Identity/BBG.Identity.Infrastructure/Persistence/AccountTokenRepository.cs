using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Identity.Infrastructure.Persistence;

internal sealed class AccountTokenRepository(IdentityDbContext db) : IAccountTokenRepository
{
    public Task<AccountToken?> FindAsync(AccountTokenPurpose purpose, string tokenHash, CancellationToken cancellationToken) =>
        db.AccountTokens.SingleOrDefaultAsync(t => t.Purpose == purpose && t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<AccountToken>> ListUnusedAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken) =>
        await db.AccountTokens.Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt == null).ToListAsync(cancellationToken);

    public void Add(AccountToken token) => db.AccountTokens.Add(token);

    public async Task RemoveAllAsync(Guid userId, CancellationToken cancellationToken) =>
        db.AccountTokens.RemoveRange(await db.AccountTokens.Where(t => t.UserId == userId).ToListAsync(cancellationToken));
}
