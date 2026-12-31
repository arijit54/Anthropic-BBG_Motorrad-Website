using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;

namespace BBG.Members.Application.UseCases;

public sealed record AddMotorcycleCommand(
    Guid MemberId, string Make, string Model, int Year, string? RegistrationNumber, string? Nickname = null, string? Story = null) : ICommand<Guid>;

internal sealed class AddMotorcycleHandler(IMemberRepository members, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<AddMotorcycleCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddMotorcycleCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var motorcycle = member.AddMotorcycle(
            command.Make, command.Model, command.Year, command.RegistrationNumber, clock.GetUtcNow(), command.Nickname, command.Story);
        if (motorcycle.IsFailure) return motorcycle.Error;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return motorcycle.Value.Id;
    }
}

public sealed record RemoveMotorcycleCommand(Guid MemberId, Guid MotorcycleId) : ICommand;

internal sealed class RemoveMotorcycleHandler(IMemberRepository members, IMotorcyclePhotoStore photos, IBikeLogRepository logs, IUnitOfWork unitOfWork)
    : ICommandHandler<RemoveMotorcycleCommand>
{
    public async Task<Result> HandleAsync(RemoveMotorcycleCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var photoId = member.Motorcycles.FirstOrDefault(m => m.Id == command.MotorcycleId)?.PhotoId;
        var result = member.RemoveMotorcycle(command.MotorcycleId);
        if (result.IsFailure) return result;

        if (await logs.GetAsync(command.MotorcycleId, cancellationToken) is { } log) logs.Remove(log);
        if (photoId is { } id) await photos.RemoveAsync(id, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record UpdateMotorcycleCommand(
    Guid MemberId, Guid MotorcycleId, string Make, string Model, int Year, string? RegistrationNumber, string? Nickname, string? Story) : ICommand;

internal sealed class UpdateMotorcycleHandler(IMemberRepository members, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<UpdateMotorcycleCommand>
{
    public async Task<Result> HandleAsync(UpdateMotorcycleCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var result = member.UpdateMotorcycle(command.MotorcycleId, command.Make, command.Model, command.Year,
            command.RegistrationNumber, command.Nickname, command.Story, clock.GetUtcNow());
        if (result.IsFailure) return result;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Both sizes of a bike's photo, as the browser prepared them.</summary>
public sealed record SetMotorcyclePhotoCommand(Guid MemberId, Guid MotorcycleId, int Width, int Height, ImageFile Thumb, ImageFile Large)
    : ICommand<Guid>;

internal sealed class SetMotorcyclePhotoHandler(IMemberRepository members, IMotorcyclePhotoStore photos, IUnitOfWork unitOfWork)
    : ICommandHandler<SetMotorcyclePhotoCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(SetMotorcyclePhotoCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;
        if (member.Motorcycles.All(m => m.Id != command.MotorcycleId)) return MemberErrors.MotorcycleNotFound;

        var files = MotorcyclePhoto.Create(member.Id, command.Thumb, command.Large);
        if (files.IsFailure) return files.Error;

        var photoId = files.Value[0].PhotoId;
        var previous = member.SetMotorcyclePhoto(command.MotorcycleId, photoId, command.Width, command.Height);
        if (previous.IsFailure) return previous.Error;

        photos.Add(files.Value);
        if (previous.Value is { } old) await photos.RemoveAsync(old, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return photoId;
    }
}

public sealed record RemoveMotorcyclePhotoCommand(Guid MemberId, Guid MotorcycleId) : ICommand;

internal sealed class RemoveMotorcyclePhotoHandler(IMemberRepository members, IMotorcyclePhotoStore photos, IUnitOfWork unitOfWork)
    : ICommandHandler<RemoveMotorcyclePhotoCommand>
{
    public async Task<Result> HandleAsync(RemoveMotorcyclePhotoCommand command, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(command.MemberId, cancellationToken);
        if (member is null) return MemberErrors.NotFound;

        var removed = member.RemoveMotorcyclePhoto(command.MotorcycleId);
        if (removed.IsFailure) return removed.Error;

        if (removed.Value is { } old) await photos.RemoveAsync(old, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
