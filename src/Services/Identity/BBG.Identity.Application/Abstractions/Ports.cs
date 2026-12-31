using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.Abstractions;

public interface IUserAccountRepository
{
    Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken);
    Task<UserAccount?> GetAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(EmailAddress email, CancellationToken cancellationToken);

    Task<bool> AnyCaptainAsync(CancellationToken cancellationToken);

    /// <summary>Accounts in name order; <paramref name="search"/> matches part of the name or e-mail address.</summary>
    Task<IReadOnlyList<UserAccount>> SearchAsync(string? search, int skip, int take, CancellationToken cancellationToken);
    void Add(UserAccount account);
    void Remove(UserAccount account);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public interface ITokenIssuer
{
    /// <param name="signedInAt">When the password was last given; now, unless a session is being prolonged.</param>
    AccessToken IssueForUser(UserAccount account, DateTimeOffset? signedInAt = null);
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

/// <summary>The e-mail addresses the club has named as ride captains.</summary>
public interface ICaptainList
{
    IReadOnlyList<EmailAddress> Emails { get; }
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
    Task RemoveAllAsync(Guid userId, CancellationToken cancellationToken);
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

/// <summary>
/// Asks every other service to erase what it holds about a member (account deletion). Fails if any
/// service could not be reached; every service's erasure is safe to repeat.
/// </summary>
public interface IMemberDataErasure
{
    Task<Result> EraseEverywhereAsync(Guid memberId, CancellationToken cancellationToken);
}
