using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

public sealed record LoginCommand(string Email, string Password) : ICommand<AuthResult>;

internal sealed class LoginHandler(IUserAccountRepository accounts, IPasswordHasher hasher, ITokenIssuer tokens)
    : ICommandHandler<LoginCommand, AuthResult>
{
    public async Task<Result<AuthResult>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return IdentityErrors.InvalidCredentials;

        var account = await accounts.FindByEmailAsync(email.Value, cancellationToken);
        if (account is null || !hasher.Verify(account.PasswordHash, command.Password))
        {
            return IdentityErrors.InvalidCredentials;
        }

        return account.ToAuthResult(tokens.IssueForUser(account));
    }
}
