using BBG.Community.Domain;

namespace BBG.Community.Application.Abstractions;

public interface IPhotoRepository
{
    Task<Photo?> GetAsync(Guid photoId, CancellationToken cancellationToken);
    void Add(Photo photo, IReadOnlyList<PhotoImage> images);
    void Remove(Photo photo);
}

public interface IStoryRepository
{
    Task<Story?> GetAsync(Guid storyId, CancellationToken cancellationToken);
    void Add(Story story);
    void Remove(Story story);
}

public sealed record PhotoDto(
    Guid Id, string Caption, string? Place, int Width, int Height, string UploaderName,
    DateTimeOffset UploadedAt, DateTimeOffset? PublishedAt, string Status);

public sealed record ImageDto(byte[] Data, string ContentType, bool Published);

public sealed record StorySummaryDto(
    Guid Id, string Kind, string Title, string Summary, Guid? CoverPhotoId, string AuthorName, DateTimeOffset PublishedAt, int ReadMinutes);

public sealed record StoryDto(
    Guid Id, string Kind, string Title, string Summary, string Body, Guid? CoverPhotoId, string AuthorName,
    DateTimeOffset PublishedAt, DateTimeOffset UpdatedAt, int ReadMinutes);

public interface ICommunityReadModel
{
    /// <summary>Newest first. <paramref name="before"/> pages back through older photos.</summary>
    Task<IReadOnlyList<PhotoDto>> ListPhotosAsync(PhotoStatus status, Guid? uploadedBy, DateTimeOffset? before, int take, CancellationToken cancellationToken);
    Task<ImageDto?> GetImageAsync(Guid photoId, ImageVariant variant, CancellationToken cancellationToken);
    Task<bool> IsPublishedAsync(Guid photoId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StorySummaryDto>> ListStoriesAsync(StoryKind? kind, int take, CancellationToken cancellationToken);
    Task<StoryDto?> GetStoryAsync(Guid storyId, CancellationToken cancellationToken);
}

/// <summary>Who is asking, as the gateway's token says.</summary>
public sealed record Viewer(Guid MemberId, string Name, bool IsCaptain);

/// <summary>Deletes everything this service stores about one member. Safe to repeat.</summary>
public interface IMemberDataEraser
{
    Task EraseAsync(Guid memberId, CancellationToken cancellationToken);
}
