using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

// What ride captains (admins) can do with other people's accounts: list them all, remove a rider, and make a rider captain or take that role away.

public sealed record AccountSummaryDto(Guid Id, string DisplayName, string Email, string Role, DateTimeOffset CreatedAt);

public sealed record AccountPageDto(IReadOnlyList<AccountSummaryDto> Items, int PageNumber, int PageSize, bool HasMore);

/// <summary>Every account, including riders who never filled in a profile.</summary>
public sealed record ListAccountsQuery(string? Search, int PageNumber, int PageSize) : IQuery<AccountPageDto>;

internal sealed class ListAccountsHandler(IUserAccountRepository accounts) : IQueryHandler<ListAccountsQuery, AccountPageDto>
{
    public const int MaxPageSize = 100;

    public async Task<Result<AccountPageDto>> HandleAsync(ListAccountsQuery query, CancellationToken cancellationToken)
    {
        if (query.PageNumber is < 1 or > 1000 || query.PageSize is < 1 or > MaxPageSize)
        {
            return Error.Validation("identity.invalid_paging", $"Page must be 1-1000 and page size 1-{MaxPageSize}.");
        }

        var search = query.Search?.Trim();
        if (search is { Length: > 60 }) search = search[..60];
        var found = await accounts.SearchAsync(string.IsNullOrEmpty(search) ? null : search,
            (query.PageNumber - 1) * query.PageSize, query.PageSize + 1, cancellationToken);
        var items = found.Take(query.PageSize)
            .Select(a => new AccountSummaryDto(a.Id, a.DisplayName, a.Email.Value, a.Role.ToString().ToLowerInvariant(), a.CreatedAt))
            .ToList();
        return new AccountPageDto(items, query.PageNumber, query.PageSize, found.Count > query.PageSize);
    }
}

/// <summary>
/// A captain removes a rider: the same complete erasure as when riders delete their own account. The captain's
/// own password is asked again, because it can't be undone. Captains can't remove themselves or each other here.
/// </summary>
public sealed record RemoveRiderCommand(Guid CaptainId, Guid RiderId, string? CaptainPassword) : ICommand;

internal sealed class RemoveRiderHandler(
    IUserAccountRepository accounts,
    IPasswordHasher hasher,
    AccountEraser eraser) : ICommandHandler<RemoveRiderCommand>
{
    public async Task<Result> HandleAsync(RemoveRiderCommand command, CancellationToken cancellationToken)
    {
        var captain = await accounts.GetAsync(command.CaptainId, cancellationToken);
        if (captain is not { Role: UserRole.Admin }) return IdentityErrors.CaptainsOnly;
        if (!hasher.Verify(captain.PasswordHash, command.CaptainPassword ?? string.Empty)) return IdentityErrors.WrongPassword;
        if (command.RiderId == command.CaptainId) return IdentityErrors.CannotRemoveYourself;

        var rider = await accounts.GetAsync(command.RiderId, cancellationToken);
        if (rider is null) return IdentityErrors.AccountNotFound;
        if (rider.Role == UserRole.Admin) return IdentityErrors.CannotRemoveCaptain;

        var erased = await eraser.EraseAsync(rider, cancellationToken);
        return erased.IsFailure && erased.Error == IdentityErrors.ErasureIncomplete ? IdentityErrors.RiderErasureIncomplete : erased;
    }
}

/// <summary>
/// A captain makes a rider captain, or takes the role away (they stay a rider). Asks the captain's own password.
/// Nobody changes their own role, so whoever does this remains a captain. The rider sees it at their next sign-in.
/// </summary>
public sealed record SetCaptainCommand(Guid CaptainId, Guid RiderId, bool IsCaptain, string? CaptainPassword) : ICommand;

internal sealed class SetCaptainHandler(
    IUserAccountRepository accounts,
    IPasswordHasher hasher,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SetCaptainCommand>
{
    public async Task<Result> HandleAsync(SetCaptainCommand command, CancellationToken cancellationToken)
    {
        var captain = await accounts.GetAsync(command.CaptainId, cancellationToken);
        if (captain is not { Role: UserRole.Admin }) return IdentityErrors.CaptainsOnly;
        if (!hasher.Verify(captain.PasswordHash, command.CaptainPassword ?? string.Empty)) return IdentityErrors.WrongPassword;
        if (command.RiderId == command.CaptainId) return IdentityErrors.CannotDemoteYourself;

        var rider = await accounts.GetAsync(command.RiderId, cancellationToken);
        if (rider is null) return IdentityErrors.AccountNotFound;
        if (command.IsCaptain == (rider.Role == UserRole.Admin)) return Result.Success();

        if (command.IsCaptain) rider.MakeCaptain();
        else rider.RemoveAsCaptain(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
