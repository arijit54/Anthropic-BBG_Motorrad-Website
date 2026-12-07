using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

public sealed record AuthResult(Guid UserId, string DisplayName, string Role, string AccessToken, DateTimeOffset ExpiresAt);

public sealed record RegisterUserCommand(string Email, string DisplayName, string Password) : ICommand<AuthResult>;

internal sealed class RegisterUserHandler(
    IUserAccountRepository accounts,
    IPasswordPolicy passwordPolicy,
    IPasswordHasher hasher,
    IRoleAssignmentPolicy rolePolicy,
    ITokenIssuer tokens,
    AccountEmails emails,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RegisterUserCommand, AuthResult>
{
    public async Task<Result<AuthResult>> HandleAsync(RegisterUserCommand command, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return email.Error;
        if (!passwordPolicy.IsSatisfiedBy(command.Password)) return IdentityErrors.WeakPassword;
        if (await accounts.ExistsAsync(email.Value, cancellationToken)) return IdentityErrors.EmailTaken;

        var now = clock.GetUtcNow();
        var account = UserAccount.Create(email.Value, command.DisplayName, hasher.Hash(command.Password), rolePolicy.RoleFor(email.Value), now);
        if (account.IsFailure) return account.Error;

        accounts.Add(account.Value);
        // The new member can sign in straight away; the e-mail asks them to confirm the address is theirs.
        await emails.SendAsync(account.Value, AccountTokenPurpose.VerifyEmail, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return account.Value.ToAuthResult(tokens.IssueForUser(account.Value));
    }
}

internal static class AuthResultMapping
{
    public static AuthResult ToAuthResult(this UserAccount account, AccessToken token) =>
        new(account.Id, account.DisplayName, account.Role.ToString().ToLowerInvariant(), token.Token, token.ExpiresAt);
}
