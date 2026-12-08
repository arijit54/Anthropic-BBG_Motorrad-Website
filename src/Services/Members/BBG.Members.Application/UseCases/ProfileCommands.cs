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

        var handle = await FreeHandleAsync(command.FullName, command.MemberId, cancellationToken);
        var member = Member.Create(command.MemberId, command.Email, command.FullName, command.PhoneNumber, command.City, handle, clock.GetUtcNow());
        if (member.IsFailure) return member.Error;

        members.Add(member.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>"asha-rao", or "asha-rao-2", "-3"… if that is taken. The unique index settles a race.</summary>
    private async Task<string> FreeHandleAsync(string fullName, Guid memberId, CancellationToken cancellationToken)
    {
        var stem = Member.SuggestHandle(fullName, Member.MaxHandleLength - 4);
        if (!await members.HandleTakenAsync(stem, memberId, cancellationToken)) return stem;
        for (var n = 2; n < 1000; n++)
        {
            var candidate = $"{stem}-{n}";
            if (!await members.HandleTakenAsync(candidate, memberId, cancellationToken)) return candidate;
        }
        return $"{stem}-{memberId.ToString("N")[..3]}";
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

/// <summary>The rider page: its handle, bio and riding years.</summary>
public sealed record UpdateShowcaseCommand(Guid MemberId, string? Handle, string? Bio, int? RidingSince) : ICommand;

internal sealed class UpdateShowcaseHandler(IMemberRepository members, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<UpdateShowcaseCommand>
{
    public async Task<Result> HandleAsync(UpdateShowcaseCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var result = member.UpdateShowcase(command.Handle, command.Bio, command.RidingSince, clock.GetUtcNow());
        if (result.IsFailure) return result;

        // The unique index is the final word if two riders pick the same handle at the same moment.
        if (await members.HandleTakenAsync(member.Handle, member.Id, cancellationToken)) return MemberErrors.HandleTaken;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
