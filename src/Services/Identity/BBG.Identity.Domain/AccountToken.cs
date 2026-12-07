using BBG.BuildingBlocks.Common.Results;

namespace BBG.Identity.Domain;

public enum AccountTokenPurpose
{
    VerifyEmail = 0,
    ResetPassword = 1
}

/// <summary>
/// A one-time code sent to the account's e-mail address: to confirm the address, or to set a new password.
/// Only a hash of the code is stored, so a leaked database cannot be used to take over accounts. A token works
/// once, until it expires, and is withdrawn when a newer one of the same kind is issued.
/// </summary>
public sealed class AccountToken
{
    public static readonly TimeSpan VerifyEmailLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan ResetPasswordLifetime = TimeSpan.FromHours(1);

    /// <summary>The least time between two e-mails of the same kind to one account.</summary>
    public static readonly TimeSpan ResendInterval = TimeSpan.FromMinutes(1);

    private AccountToken() { } // EF Core

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public AccountTokenPurpose Purpose { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    public static AccountToken Issue(Guid userId, AccountTokenPurpose purpose, string tokenHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(tokenHash)) throw new ArgumentException("Token hash is required.", nameof(tokenHash));
        return new AccountToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Purpose = purpose,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = now + (purpose == AccountTokenPurpose.VerifyEmail ? VerifyEmailLifetime : ResetPasswordLifetime)
        };
    }

    public bool IsActiveAt(DateTimeOffset now) => UsedAt is null && now < ExpiresAt;

    /// <summary>Spends the token. Fails if it was already used or has expired.</summary>
    public Result Use(DateTimeOffset now)
    {
        if (!IsActiveAt(now)) return IdentityErrors.InvalidOrExpiredLink;
        UsedAt = now;
        return Result.Success();
    }

    /// <summary>Withdraws an unused token (a newer one replaces it, or the password changed).</summary>
    public void Withdraw(DateTimeOffset now)
    {
        if (UsedAt is null) UsedAt = now;
    }
}
