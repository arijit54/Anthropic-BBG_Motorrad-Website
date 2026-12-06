using BBG.Community.Application.Abstractions;
using BBG.Community.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Community.Infrastructure.Persistence;

internal sealed class PhotoRepository(CommunityDbContext db) : IPhotoRepository
{
    public Task<Photo?> GetAsync(Guid photoId, CancellationToken cancellationToken) =>
        db.Photos.SingleOrDefaultAsync(p => p.Id == photoId, cancellationToken);

    public void Add(Photo photo, IReadOnlyList<PhotoImage> images)
    {
        db.Photos.Add(photo);
        db.PhotoImages.AddRange(images);
    }

    // The images go with it: the foreign key cascades in the database.
    public void Remove(Photo photo) => db.Photos.Remove(photo);
}

internal sealed class StoryRepository(CommunityDbContext db) : IStoryRepository
{
    public Task<Story?> GetAsync(Guid storyId, CancellationToken cancellationToken) =>
        db.Stories.SingleOrDefaultAsync(s => s.Id == storyId, cancellationToken);

    public void Add(Story story) => db.Stories.Add(story);
    public void Remove(Story story) => db.Stories.Remove(story);
}

internal sealed class CommunityReadModel(CommunityDbContext db) : ICommunityReadModel
{
    public async Task<IReadOnlyList<PhotoDto>> ListPhotosAsync(
        PhotoStatus status, Guid? uploadedBy, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        var query = db.Photos.AsNoTracking().Where(p => p.Status == status);
        if (uploadedBy is { } member) query = query.Where(p => p.UploadedBy == member);

        // Published photos are ordered by when they went public, waiting ones by when they were shared.
        if (status == PhotoStatus.Published)
        {
            if (before is { } b) query = query.Where(p => p.PublishedAt < b);
            query = query.OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.Id);
        }
        else
        {
            query = query.OrderBy(p => p.UploadedAt);
        }

        return await query.Take(take)
            .Select(p => new PhotoDto(p.Id, p.Caption, p.Place, p.Width, p.Height, p.UploaderName, p.UploadedAt, p.PublishedAt, p.Status.ToString()))
            .ToListAsync(cancellationToken);
    }

    public async Task<ImageDto?> GetImageAsync(Guid photoId, ImageVariant variant, CancellationToken cancellationToken) =>
        await (from i in db.PhotoImages.AsNoTracking()
               join p in db.Photos on i.PhotoId equals p.Id
               where i.PhotoId == photoId && i.Variant == variant
               select new ImageDto(i.Data, i.ContentType, p.Status == PhotoStatus.Published))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsPublishedAsync(Guid photoId, CancellationToken cancellationToken) =>
        db.Photos.AnyAsync(p => p.Id == photoId && p.Status == PhotoStatus.Published, cancellationToken);

    public async Task<IReadOnlyList<StorySummaryDto>> ListStoriesAsync(StoryKind? kind, int take, CancellationToken cancellationToken)
    {
        var query = db.Stories.AsNoTracking();
        if (kind is { } k) query = query.Where(s => s.Kind == k);
        return await query.OrderByDescending(s => s.PublishedAt).Take(take)
            .Select(s => new StorySummaryDto(s.Id, s.Kind.ToString(), s.Title, s.Summary, s.CoverPhotoId, s.AuthorName, s.PublishedAt, s.ReadMinutes))
            .ToListAsync(cancellationToken);
    }

    public Task<StoryDto?> GetStoryAsync(Guid storyId, CancellationToken cancellationToken) =>
        db.Stories.AsNoTracking().Where(s => s.Id == storyId)
            .Select(s => new StoryDto(s.Id, s.Kind.ToString(), s.Title, s.Summary, s.Body, s.CoverPhotoId, s.AuthorName,
                s.PublishedAt, s.UpdatedAt, s.ReadMinutes))
            .SingleOrDefaultAsync(cancellationToken);
}
