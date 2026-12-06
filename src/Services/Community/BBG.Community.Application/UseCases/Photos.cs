using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Community.Application.Abstractions;
using BBG.Community.Domain;

namespace BBG.Community.Application.UseCases;

public sealed record SharePhotoCommand(
    string Caption, string? Place, int Width, int Height, ImageFile Thumb, ImageFile Large, Viewer Viewer) : ICommand<PhotoDto>;

internal sealed class SharePhotoHandler(IPhotoRepository photos, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<SharePhotoCommand, PhotoDto>
{
    public async Task<Result<PhotoDto>> HandleAsync(SharePhotoCommand command, CancellationToken cancellationToken)
    {
        var shared = Photo.Share(
            command.Caption, command.Place, command.Width, command.Height, command.Thumb, command.Large,
            command.Viewer.MemberId, command.Viewer.Name, command.Viewer.IsCaptain, clock.GetUtcNow());
        if (shared.IsFailure) return shared.Error;

        var photo = shared.Value;
        photos.Add(photo, [new PhotoImage(photo.Id, ImageVariant.Thumb, command.Thumb), new PhotoImage(photo.Id, ImageVariant.Large, command.Large)]);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return photo.ToDto();
    }
}

public sealed record PublishPhotoCommand(Guid PhotoId) : ICommand;

internal sealed class PublishPhotoHandler(IPhotoRepository photos, IUnitOfWork unitOfWork, TimeProvider clock) : ICommandHandler<PublishPhotoCommand>
{
    public async Task<Result> HandleAsync(PublishPhotoCommand command, CancellationToken cancellationToken)
    {
        var photo = await photos.GetAsync(command.PhotoId, cancellationToken);
        if (photo is null) return CommunityErrors.PhotoNotFound;
        photo.Publish(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record RemovePhotoCommand(Guid PhotoId, Viewer Viewer) : ICommand;

internal sealed class RemovePhotoHandler(IPhotoRepository photos, IUnitOfWork unitOfWork) : ICommandHandler<RemovePhotoCommand>
{
    public async Task<Result> HandleAsync(RemovePhotoCommand command, CancellationToken cancellationToken)
    {
        var photo = await photos.GetAsync(command.PhotoId, cancellationToken);
        if (photo is null) return Result.Success(); // already gone
        if (!photo.CanBeRemovedBy(command.Viewer.MemberId, command.Viewer.IsCaptain)) return CommunityErrors.NotYourPhoto;

        photos.Remove(photo);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>The public gallery: published photos, newest first.</summary>
public sealed record ListPhotosQuery(DateTimeOffset? Before, int Take) : IQuery<IReadOnlyList<PhotoDto>>;

/// <summary>Photos waiting for a captain.</summary>
public sealed record ListPendingPhotosQuery : IQuery<IReadOnlyList<PhotoDto>>;

/// <summary>Everything a rider has shared, published or not.</summary>
public sealed record ListMyPhotosQuery(Guid MemberId) : IQuery<IReadOnlyList<PhotoDto>>;

internal sealed class PhotoQueries(ICommunityReadModel read) :
    IQueryHandler<ListPhotosQuery, IReadOnlyList<PhotoDto>>,
    IQueryHandler<ListPendingPhotosQuery, IReadOnlyList<PhotoDto>>,
    IQueryHandler<ListMyPhotosQuery, IReadOnlyList<PhotoDto>>
{
    public const int MaxPage = 60;

    public async Task<Result<IReadOnlyList<PhotoDto>>> HandleAsync(ListPhotosQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PhotoDto>>.Success(
            await read.ListPhotosAsync(PhotoStatus.Published, null, query.Before, Math.Clamp(query.Take, 1, MaxPage), cancellationToken));

    public async Task<Result<IReadOnlyList<PhotoDto>>> HandleAsync(ListPendingPhotosQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PhotoDto>>.Success(await read.ListPhotosAsync(PhotoStatus.PendingReview, null, null, 100, cancellationToken));

    public async Task<Result<IReadOnlyList<PhotoDto>>> HandleAsync(ListMyPhotosQuery query, CancellationToken cancellationToken)
    {
        // Waiting for a captain first, then what is already in the gallery.
        var pending = await read.ListPhotosAsync(PhotoStatus.PendingReview, query.MemberId, null, 100, cancellationToken);
        var published = await read.ListPhotosAsync(PhotoStatus.Published, query.MemberId, null, 100, cancellationToken);
        return Result<IReadOnlyList<PhotoDto>>.Success([.. pending, .. published]);
    }
}

public sealed record GetPhotoImageQuery(Guid PhotoId, ImageVariant Variant) : IQuery<ImageDto>;

internal sealed class GetPhotoImageHandler(ICommunityReadModel read) : IQueryHandler<GetPhotoImageQuery, ImageDto>
{
    public async Task<Result<ImageDto>> HandleAsync(GetPhotoImageQuery query, CancellationToken cancellationToken) =>
        await read.GetImageAsync(query.PhotoId, query.Variant, cancellationToken) is { } image
            ? image
            : CommunityErrors.PhotoNotFound;
}

internal static class PhotoMapping
{
    public static PhotoDto ToDto(this Photo p) =>
        new(p.Id, p.Caption, p.Place, p.Width, p.Height, p.UploaderName, p.UploadedAt, p.PublishedAt, p.Status.ToString());
}
