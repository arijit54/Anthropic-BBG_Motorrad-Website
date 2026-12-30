using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

/// <summary>
/// Makes riders captains whose address was added to the captain list after they signed up. It never takes the role
/// away: a mistyped or missing setting must not lock every captain out. Someone a captain removed as captain stays a
/// rider although still listed, unless the club has no captain left at all.
/// </summary>
public sealed record PromoteCaptainsCommand : ICommand<int>;

internal sealed class PromoteCaptainsHandler(IUserAccountRepository accounts, ICaptainList captains, IUnitOfWork unitOfWork)
    : ICommandHandler<PromoteCaptainsCommand, int>
{
    public async Task<Result<int>> HandleAsync(PromoteCaptainsCommand command, CancellationToken cancellationToken)
    {
        var promoted = 0;
        var hasCaptain = await accounts.AnyCaptainAsync(cancellationToken);
        foreach (var email in captains.Emails)
        {
            if (await accounts.FindByEmailAsync(email, cancellationToken) is not { Role: not UserRole.Admin } account) continue;
            if (account.CaptainRemovedAt is not null && hasCaptain) continue;
            account.MakeCaptain();
            promoted++;
        }
        if (promoted > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        return promoted;
    }
}
