using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Community.Application.Abstractions;

namespace BBG.Community.Application.UseCases;

/// <summary>A rider deleted their account: erase what this service holds about them (the photos they uploaded and the stories they wrote).</summary>
public sealed record EraseMemberDataCommand(Guid MemberId) : ICommand;

internal sealed class EraseMemberDataHandler(IMemberDataEraser eraser) : ICommandHandler<EraseMemberDataCommand>
{
    public async Task<Result> HandleAsync(EraseMemberDataCommand command, CancellationToken cancellationToken)
    {
        await eraser.EraseAsync(command.MemberId, cancellationToken);
        return Result.Success();
    }
}
