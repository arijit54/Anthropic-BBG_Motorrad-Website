using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Gear.Application.Abstractions;

namespace BBG.Gear.Application.UseCases;

/// <summary>A rider deleted their account: erase what this service holds about them (their listings (with photos and the interest shown in them) and the interest they showed in others').</summary>
public sealed record EraseMemberDataCommand(Guid MemberId) : ICommand;

internal sealed class EraseMemberDataHandler(IMemberDataEraser eraser) : ICommandHandler<EraseMemberDataCommand>
{
    public async Task<Result> HandleAsync(EraseMemberDataCommand command, CancellationToken cancellationToken)
    {
        await eraser.EraseAsync(command.MemberId, cancellationToken);
        return Result.Success();
    }
}
