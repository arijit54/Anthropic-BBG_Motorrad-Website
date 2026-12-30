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

    public Task<bool> AnyCaptainAsync(CancellationToken cancellationToken) =>
        db.UserAccounts.AnyAsync(x => x.Role == UserRole.Admin, cancellationToken);

    public async Task<IReadOnlyList<UserAccount>> SearchAsync(string? search, int skip, int take, CancellationToken cancellationToken)
    {
        var accounts = db.UserAccounts.AsNoTracking();
        if (search is not null)
        {
            var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            // The casts reach the stored text behind the EmailAddress value object.
            accounts = accounts.Where(x => EF.Functions.ILike(x.DisplayName, pattern, "\\")
                || EF.Functions.ILike((string)(object)x.Email, pattern, "\\"));
        }
        return await accounts.OrderBy(x => x.DisplayName).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);
    }

    public void Add(UserAccount account) => db.UserAccounts.Add(account);

    public void Remove(UserAccount account) => db.UserAccounts.Remove(account);
}
