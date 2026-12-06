using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;

namespace BBG.Members.Application.UseCases;

public sealed record AddMotorcycleCommand(Guid MemberId, string Make, string Model, int Year, string? RegistrationNumber) : ICommand<Guid>;

internal sealed class AddMotorcycleHandler(IMemberRepository members, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<AddMotorcycleCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddMotorcycleCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var motorcycle = member.AddMotorcycle(command.Make, command.Model, command.Year, command.RegistrationNumber, clock.GetUtcNow());
        if (motorcycle.IsFailure) return motorcycle.Error;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return motorcycle.Value.Id;
    }
}

public sealed record RemoveMotorcycleCommand(Guid MemberId, Guid MotorcycleId) : ICommand;

internal sealed class RemoveMotorcycleHandler(IMemberRepository members, IUnitOfWork unitOfWork) : ICommandHandler<RemoveMotorcycleCommand>
{
    public async Task<Result> HandleAsync(RemoveMotorcycleCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var result = member.RemoveMotorcycle(command.MotorcycleId);
        if (result.IsFailure) return result;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
