using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Notifications.Application.Abstractions;

namespace BBG.Notifications.Application.UseCases;

/// <summary>A rider deleted their account: erase what this service holds about them (their inbox and the phones and browsers registered for alerts).</summary>
public sealed record EraseMemberDataCommand(Guid MemberId) : ICommand;

internal sealed class EraseMemberDataHandler(IMemberDataEraser eraser) : ICommandHandler<EraseMemberDataCommand>
{
    public async Task<Result> HandleAsync(EraseMemberDataCommand command, CancellationToken cancellationToken)
    {
        await eraser.EraseAsync(command.MemberId, cancellationToken);
        return Result.Success();
    }
}
