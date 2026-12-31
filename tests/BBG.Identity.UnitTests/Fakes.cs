using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Identity.Infrastructure.Security;
using BBG.Testing;
using Microsoft.Extensions.Options;

namespace BBG.Identity.UnitTests;

internal sealed class InMemoryAccounts : IUserAccountRepository
{
    public List<UserAccount> Items { get; } = [];
    public Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(a => a.Email == email));
    public Task<UserAccount?> GetAsync(Guid userId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(a => a.Id == userId));
    public Task<bool> ExistsAsync(EmailAddress email, CancellationToken ct) => Task.FromResult(Items.Any(a => a.Email == email));
    public Task<bool> AnyCaptainAsync(CancellationToken ct) => Task.FromResult(Items.Any(a => a.Role == UserRole.Admin));
    public Task<IReadOnlyList<UserAccount>> SearchAsync(string? search, int skip, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UserAccount>>(Items
            .Where(a => search is null || a.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase) || a.Email.Value.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.DisplayName).Skip(skip).Take(take).ToList());
    public void Add(UserAccount account) => Items.Add(account);
    public void Remove(UserAccount account) => Items.Remove(account);
}

internal sealed class InMemoryAccountTokens : IAccountTokenRepository
{
    public List<AccountToken> Items { get; } = [];
    public Task<AccountToken?> FindAsync(AccountTokenPurpose purpose, string tokenHash, CancellationToken ct) =>
        Task.FromResult(Items.SingleOrDefault(t => t.Purpose == purpose && t.TokenHash == tokenHash));
    public Task<IReadOnlyList<AccountToken>> ListUnusedAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AccountToken>>(Items.Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt is null).ToList());
    public void Add(AccountToken token) => Items.Add(token);
    public Task RemoveAllAsync(Guid userId, CancellationToken ct) { Items.RemoveAll(t => t.UserId == userId); return Task.CompletedTask; }
}

internal sealed class PlainHasher : IPasswordHasher
{
    public string Hash(string password) => "hashed:" + password;
    public bool Verify(string hash, string password) => hash == "hashed:" + password;
}

internal sealed class FakeTokens : ITokenIssuer
{
    public AccessToken IssueForUser(UserAccount account, DateTimeOffset? signedInAt = null) => new($"user-token:{account.Id}", DateTimeOffset.MaxValue);
    public AccessToken IssueForService(string clientId) => new($"service-token:{clientId}", DateTimeOffset.MaxValue);
}

internal static class Fakes
{
    public static WebsiteAccountLinks Links() => new(Options.Create(new AccountLinksOptions { WebsiteUrl = "https://bbg.example/" }));

    public static AccountEmails Emails(RecordingOutbox outbox, InMemoryAccountTokens? tokens = null) =>
        new(tokens ?? new InMemoryAccountTokens(), new OneTimeCodeGenerator(), Links(), outbox);
}
