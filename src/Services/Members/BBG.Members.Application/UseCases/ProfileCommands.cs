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

/// <summary>What the rider shows the public: whether their profile is public, its handle, bio and riding years.</summary>
public sealed record UpdateShowcaseCommand(Guid MemberId, bool IsPublic, string? Handle, string? Bio, int? RidingSince) : ICommand;

internal sealed class UpdateShowcaseHandler(IMemberRepository members, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<UpdateShowcaseCommand>
{
    public async Task<Result> HandleAsync(UpdateShowcaseCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var result = member.UpdateShowcase(command.IsPublic, command.Handle, command.Bio, command.RidingSince, clock.GetUtcNow());
        if (result.IsFailure) return result;

        // The unique index is the final word if two riders pick the same handle at the same moment.
        if (member.Handle is { } handle && await members.HandleTakenAsync(handle, member.Id, cancellationToken)) return MemberErrors.HandleTaken;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
