using BBG.Identity.Domain;

namespace BBG.Identity.Application.Abstractions;

public interface IUserAccountRepository
{
    Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken);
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
