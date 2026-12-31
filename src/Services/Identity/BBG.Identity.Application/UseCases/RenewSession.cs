using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

/// <summary>
/// A fresh access token for a rider who is still signed in, so a long day's ride does not end in a sign-in page
/// (or an SOS that is refused) hours into it. <paramref name="SignedInAt"/> is when they last gave their password.
/// </summary>
public sealed record RenewSessionCommand(Guid UserId, DateTimeOffset SignedInAt) : ICommand<AuthResult>;

internal sealed class RenewSessionHandler(IUserAccountRepository accounts, ITokenIssuer tokens, TimeProvider clock)
    : ICommandHandler<RenewSessionCommand, AuthResult>
{
    /// <summary>One day of riding. After that the password is asked again.</summary>
    public static readonly TimeSpan MaxSession = TimeSpan.FromHours(24);

    public async Task<Result<AuthResult>> HandleAsync(RenewSessionCommand command, CancellationToken cancellationToken)
    {
        if (clock.GetUtcNow() - command.SignedInAt > MaxSession) return IdentityErrors.SessionTooOld;

        var account = await accounts.GetAsync(command.UserId, cancellationToken);
        if (account is null) return IdentityErrors.AccountNotFound;
        // Changing the password is how a rider shuts others out: sign-ins from before it are not prolonged.
        if (account.PasswordChangedAt > command.SignedInAt) return IdentityErrors.SessionTooOld;

        return account.ToAuthResult(tokens.IssueForUser(account, command.SignedInAt));
    }
}
