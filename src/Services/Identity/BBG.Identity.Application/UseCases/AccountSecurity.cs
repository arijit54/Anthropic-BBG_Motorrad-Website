using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Identity;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

// E-mail verification and password management. Links in e-mails carry one-time codes (AccountToken); the e-mails
// themselves are sent by the Notifications service, from the integration events queued here in the same transaction.

/// <summary>Issues one-time codes and queues the e-mail that carries them.</summary>
internal sealed class AccountEmails(
    IAccountTokenRepository tokens,
    IOneTimeCodeGenerator codes,
    IAccountLinks links,
    IIntegrationEventOutbox outbox)
{
    /// <summary>
    /// Withdraws the account's earlier codes of this kind and queues an e-mail with a fresh one.
    /// Returns false (and sends nothing) when the last one went out less than a minute ago.
    /// </summary>
    public async Task<bool> SendAsync(UserAccount account, AccountTokenPurpose purpose, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var earlier = await tokens.ListUnusedAsync(account.Id, purpose, cancellationToken);
        if (earlier.Any(t => now - t.CreatedAt < AccountToken.ResendInterval)) return false;
        foreach (var token in earlier) token.Withdraw(now);

        var code = codes.Create();
        var issued = AccountToken.Issue(account.Id, purpose, code.Hash, now);
        tokens.Add(issued);

        outbox.Enqueue(purpose == AccountTokenPurpose.VerifyEmail
            ? new EmailVerificationRequested(account.Id, account.Email.Value, account.DisplayName, links.VerifyEmail(code.Code), issued.ExpiresAt)
            : new PasswordResetRequested(account.Id, account.Email.Value, account.DisplayName, links.ResetPassword(code.Code), issued.ExpiresAt));
        return true;
    }

    /// <summary>The usable token behind a code from a link, if any.</summary>
    public async Task<AccountToken?> RedeemableAsync(AccountTokenPurpose purpose, string? code, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 200) return null;
        var token = await tokens.FindAsync(purpose, codes.HashOf(code.Trim()), cancellationToken);
        return token is not null && token.IsActiveAt(now) ? token : null;
    }

    /// <summary>After a password change, reset links that are still out there must stop working.</summary>
    public async Task WithdrawAsync(Guid userId, AccountTokenPurpose purpose, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var token in await tokens.ListUnusedAsync(userId, purpose, cancellationToken)) token.Withdraw(now);
    }

    public void NotifyPasswordChanged(UserAccount account, DateTimeOffset now, bool viaResetLink) =>
        outbox.Enqueue(new PasswordChanged(account.Id, account.Email.Value, account.DisplayName, now, viaResetLink));
}

// ---------- The account as its owner sees it ----------

public sealed record AccountDto(Guid Id, string Email, string DisplayName, string Role, bool EmailVerified, DateTimeOffset? PasswordChangedAt);

public sealed record GetMyAccountQuery(Guid UserId) : IQuery<AccountDto>;

internal sealed class GetMyAccountHandler(IUserAccountRepository accounts) : IQueryHandler<GetMyAccountQuery, AccountDto>
{
    public async Task<Result<AccountDto>> HandleAsync(GetMyAccountQuery query, CancellationToken cancellationToken)
    {
        var account = await accounts.GetAsync(query.UserId, cancellationToken);
        if (account is null) return IdentityErrors.AccountNotFound;
        return new AccountDto(account.Id, account.Email.Value, account.DisplayName, account.Role.ToString().ToLowerInvariant(),
            account.IsEmailVerified, account.PasswordChangedAt);
    }
}

// ---------- E-mail verification ----------

/// <summary>The member opened the link from the verification e-mail.</summary>
public sealed record VerifyEmailCommand(string Token) : ICommand;

internal sealed class VerifyEmailHandler(AccountEmails emails, IUserAccountRepository accounts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<VerifyEmailCommand>
{
    public async Task<Result> HandleAsync(VerifyEmailCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var token = await emails.RedeemableAsync(AccountTokenPurpose.VerifyEmail, command.Token, now, cancellationToken);
        if (token is null) return IdentityErrors.InvalidOrExpiredLink;

        var account = await accounts.GetAsync(token.UserId, cancellationToken);
        if (account is null) return IdentityErrors.InvalidOrExpiredLink;

        token.Use(now);
        account.MarkEmailVerified(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>"Send the link again": for a signed-in member whose address is not verified yet.</summary>
public sealed record ResendVerificationCommand(Guid UserId) : ICommand;

internal sealed class ResendVerificationHandler(AccountEmails emails, IUserAccountRepository accounts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ResendVerificationCommand>
{
    public async Task<Result> HandleAsync(ResendVerificationCommand command, CancellationToken cancellationToken)
    {
        var account = await accounts.GetAsync(command.UserId, cancellationToken);
        if (account is null) return IdentityErrors.AccountNotFound;
        if (account.IsEmailVerified) return Result.Success(); // nothing to do

        if (!await emails.SendAsync(account, AccountTokenPurpose.VerifyEmail, clock.GetUtcNow(), cancellationToken)) return IdentityErrors.TooSoon;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- Forgotten password ----------

/// <summary>
/// "Forgot password": e-mails a reset link if the address has an account. Always succeeds, so the answer never
/// tells anyone whether an address is registered.
/// </summary>
public sealed record RequestPasswordResetCommand(string Email) : ICommand;

internal sealed class RequestPasswordResetHandler(AccountEmails emails, IUserAccountRepository accounts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RequestPasswordResetCommand>
{
    public async Task<Result> HandleAsync(RequestPasswordResetCommand command, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return email.Error; // a typo is worth pointing out; it reveals nothing

        var account = await accounts.FindByEmailAsync(email.Value, cancellationToken);
        if (account is not null && await emails.SendAsync(account, AccountTokenPurpose.ResetPassword, clock.GetUtcNow(), cancellationToken))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>The member opened the reset link and chose a new password. Signs them in.</summary>
public sealed record ResetPasswordCommand(string Token, string NewPassword) : ICommand<AuthResult>;

internal sealed class ResetPasswordHandler(
    AccountEmails emails,
    IUserAccountRepository accounts,
    IPasswordPolicy passwordPolicy,
    IPasswordHasher hasher,
    ITokenIssuer tokenIssuer,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ResetPasswordCommand, AuthResult>
{
    public async Task<Result<AuthResult>> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var token = await emails.RedeemableAsync(AccountTokenPurpose.ResetPassword, command.Token, now, cancellationToken);
        if (token is null) return IdentityErrors.InvalidOrExpiredLink;
        if (!passwordPolicy.IsSatisfiedBy(command.NewPassword)) return IdentityErrors.WeakPassword;

        var account = await accounts.GetAsync(token.UserId, cancellationToken);
        if (account is null) return IdentityErrors.InvalidOrExpiredLink;

        token.Use(now);
        await emails.WithdrawAsync(account.Id, AccountTokenPurpose.ResetPassword, now, cancellationToken);
        account.ChangePasswordHash(hasher.Hash(command.NewPassword), now);
        account.MarkEmailVerified(now); // the link reached their inbox, so the address is theirs
        emails.NotifyPasswordChanged(account, now, viaResetLink: true);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return account.ToAuthResult(tokenIssuer.IssueForUser(account));
    }
}

// ---------- Changing the password while signed in ----------

public sealed record ChangePasswordCommand(Guid UserId, string CurrentPassword, string NewPassword) : ICommand;

internal sealed class ChangePasswordHandler(
    AccountEmails emails,
    IUserAccountRepository accounts,
    IPasswordPolicy passwordPolicy,
    IPasswordHasher hasher,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ChangePasswordCommand>
{
    public async Task<Result> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var account = await accounts.GetAsync(command.UserId, cancellationToken);
        if (account is null) return IdentityErrors.AccountNotFound;
        if (!hasher.Verify(account.PasswordHash, command.CurrentPassword ?? string.Empty)) return IdentityErrors.WrongCurrentPassword;
        if (!passwordPolicy.IsSatisfiedBy(command.NewPassword)) return IdentityErrors.WeakPassword;
        if (hasher.Verify(account.PasswordHash, command.NewPassword)) return IdentityErrors.SamePassword;

        var now = clock.GetUtcNow();
        account.ChangePasswordHash(hasher.Hash(command.NewPassword), now);
        await emails.WithdrawAsync(account.Id, AccountTokenPurpose.ResetPassword, now, cancellationToken);
        emails.NotifyPasswordChanged(account, now, viaResetLink: false);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
