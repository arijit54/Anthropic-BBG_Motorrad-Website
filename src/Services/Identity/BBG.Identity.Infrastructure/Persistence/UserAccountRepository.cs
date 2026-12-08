using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Identity.Infrastructure.Persistence;

internal sealed class UserAccountRepository(IdentityDbContext db) : IUserAccountRepository
{
    public Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken) =>
        db.UserAccounts.SingleOrDefaultAsync(x => x.Email == email, cancellationToken);

    public Task<UserAccount?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserAccounts.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);

    public Task<bool> ExistsAsync(EmailAddress email, CancellationToken cancellationToken) =>
        db.UserAccounts.AnyAsync(x => x.Email == email, cancellationToken);

    public void Add(UserAccount account) => db.UserAccounts.Add(account);

    public void Remove(UserAccount account) => db.UserAccounts.Remove(account);
}
