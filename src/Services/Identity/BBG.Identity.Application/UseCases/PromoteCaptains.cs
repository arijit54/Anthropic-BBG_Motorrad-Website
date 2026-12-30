using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

/// <summary>
/// Makes riders captains whose address was added to the captain list after they signed up. It never takes the role
/// away: a mistyped or missing setting must not lock every captain out.
/// </summary>
public sealed record PromoteCaptainsCommand : ICommand<int>;

internal sealed class PromoteCaptainsHandler(IUserAccountRepository accounts, ICaptainList captains, IUnitOfWork unitOfWork)
    : ICommandHandler<PromoteCaptainsCommand, int>
{
    public async Task<Result<int>> HandleAsync(PromoteCaptainsCommand command, CancellationToken cancellationToken)
    {
        var promoted = 0;
        foreach (var email in captains.Emails)
        {
            if (await accounts.FindByEmailAsync(email, cancellationToken) is not { Role: not UserRole.Admin } account) continue;
            account.MakeCaptain();
            promoted++;
        }
        if (promoted > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        return promoted;
    }
}
