using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;

namespace BBG.Members.Application.UseCases;

public sealed record CreateProfileCommand(Guid MemberId, string Email, string FullName, string PhoneNumber, string? City) : ICommand;

internal sealed class CreateProfileHandler(IMemberRepository members, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CreateProfileCommand>
{
    public async Task<Result> HandleAsync(CreateProfileCommand command, CancellationToken cancellationToken)
    {
        if (await members.ExistsAsync(command.MemberId, cancellationToken)) return MemberErrors.AlreadyExists;

        var member = Member.Create(command.MemberId, command.Email, command.FullName, command.PhoneNumber, command.City, clock.GetUtcNow());
        if (member.IsFailure) return member.Error;

        members.Add(member.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record UpdateProfileCommand(Guid MemberId, string FullName, string PhoneNumber, string? City) : ICommand;

internal sealed class UpdateProfileHandler(IMemberRepository members, IUnitOfWork unitOfWork) : ICommandHandler<UpdateProfileCommand>
{
    public async Task<Result> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var result = member.UpdateProfile(command.FullName, command.PhoneNumber, command.City);
        if (result.IsFailure) return result;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
