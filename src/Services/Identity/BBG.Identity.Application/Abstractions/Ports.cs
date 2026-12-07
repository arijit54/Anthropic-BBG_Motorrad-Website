using BBG.Identity.Domain;

namespace BBG.Identity.Application.Abstractions;

public interface IUserAccountRepository
{
    Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken);
    Task<UserAccount?> GetAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(EmailAddress email, CancellationToken cancellationToken);
    void Add(UserAccount account);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public interface ITokenIssuer
{
    AccessToken IssueForUser(UserAccount account);
    AccessToken IssueForService(string clientId);
}

public interface IServiceClientValidator
{
    bool IsValid(string clientId, string clientSecret);
}

/// <summary>Strategy deciding which role a newly registered account receives.</summary>
public interface IRoleAssignmentPolicy
{
    UserRole RoleFor(EmailAddress email);
}

public interface IPasswordPolicy
{
    bool IsSatisfiedBy(string password);
}

public interface IAccountTokenRepository
{
    Task<AccountToken?> FindAsync(AccountTokenPurpose purpose, string tokenHash, CancellationToken cancellationToken);

    /// <summary>The account's tokens of this kind that are not used yet (they may have expired).</summary>
    Task<IReadOnlyList<AccountToken>> ListUnusedAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken);
    void Add(AccountToken token);
}

/// <summary>A one-time code for a link: the code goes in the e-mail, only its hash is stored.</summary>
public sealed record OneTimeCode(string Code, string Hash);

public interface IOneTimeCodeGenerator
{
    OneTimeCode Create();
    string HashOf(string code);
}

/// <summary>Where the links in account e-mails lead (pages of the website).</summary>
public interface IAccountLinks
{
    string VerifyEmail(string code);
    string ResetPassword(string code);
}
