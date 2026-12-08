using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

/// <summary>
/// A rider deletes their account (required by Google Play and the App Store). The password is asked
/// again; then every service erases the rider's data, and the login goes last, so a failure halfway
/// leaves an account the rider can sign in to and delete again.
/// </summary>
public sealed record DeleteAccountCommand(Guid UserId, string? Password) : ICommand;

internal sealed class DeleteAccountHandler(
    IUserAccountRepository accounts,
    IAccountTokenRepository tokens,
    IPasswordHasher hasher,
    IMemberDataErasure erasure,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteAccountCommand>
{
    public async Task<Result> HandleAsync(DeleteAccountCommand command, CancellationToken cancellationToken)
    {
        var account = await accounts.GetAsync(command.UserId, cancellationToken);
        if (account is null) return IdentityErrors.AccountNotFound;
        if (!hasher.Verify(account.PasswordHash, command.Password ?? string.Empty)) return IdentityErrors.WrongPassword;

        var erased = await erasure.EraseEverywhereAsync(account.Id, cancellationToken);
        if (erased.IsFailure) return erased;

        await tokens.RemoveAllAsync(account.Id, cancellationToken);
        accounts.Remove(account);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
