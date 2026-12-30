using BBG.BuildingBlocks.Common.Results;

namespace BBG.Identity.Domain;

/// <summary>Credentials and role of a club member. Profile data lives in the Members service.</summary>
public sealed class UserAccount
{
    public const int MaxDisplayNameLength = 100;

    private UserAccount() { } // EF Core

    public Guid Id { get; private set; }
    public EmailAddress Email { get; private set; } = null!;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the member proved they own the e-mail address (opened the link we sent). Null until then.</summary>
    public DateTimeOffset? EmailVerifiedAt { get; private set; }
    public DateTimeOffset? PasswordChangedAt { get; private set; }

    public bool IsEmailVerified => EmailVerifiedAt is not null;

    public static Result<UserAccount> Create(EmailAddress email, string displayName, string passwordHash, UserRole role, DateTimeOffset now)
    {
        displayName = displayName?.Trim() ?? string.Empty;
        if (displayName.Length is 0 or > MaxDisplayNameLength) return IdentityErrors.InvalidDisplayName;
        if (string.IsNullOrWhiteSpace(passwordHash)) throw new ArgumentException("Password hash is required.", nameof(passwordHash));

        return new UserAccount
        {
            Id = Guid.NewGuid(),
            Email = email,
            DisplayName = displayName,
            PasswordHash = passwordHash,
            Role = role,
            CreatedAt = now
        };
    }

    public void ChangePasswordHash(string newHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(newHash)) throw new ArgumentException("Password hash is required.", nameof(newHash));
        PasswordHash = newHash;
        PasswordChangedAt = now;
    }

    /// <summary>When a captain took the captain role away. The configured captain list then no longer gives it back by itself.</summary>
    public DateTimeOffset? CaptainRemovedAt { get; private set; }

    public void MakeCaptain() => (Role, CaptainRemovedAt) = (UserRole.Admin, null);

    public void RemoveAsCaptain(DateTimeOffset now) => (Role, CaptainRemovedAt) = (UserRole.Member, now);

    public void MarkEmailVerified(DateTimeOffset now) => EmailVerifiedAt ??= now;
}

public enum UserRole
{
    Member = 0,
    Admin = 1
}
