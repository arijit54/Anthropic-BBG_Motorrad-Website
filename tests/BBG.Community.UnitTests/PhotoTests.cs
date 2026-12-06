using BBG.BuildingBlocks.Common.Results;
using BBG.Community.Application.Abstractions;
using BBG.Community.Application.UseCases;
using BBG.Community.Domain;
using BBG.Testing;

namespace BBG.Community.UnitTests;

public class PhotoTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 12, 1);

    internal static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
    internal static readonly byte[] Webp = [.. "RIFF"u8.ToArray(), 0x24, 0, 0, 0, .. "WEBPVP8 "u8.ToArray()];

    internal static ImageFile JpegFile => new(Jpeg, "image/jpeg");

    private static Result<Photo> Share(bool captain = false, string caption = "Sunrise over Kanchenjunga", ImageFile? large = null) =>
        Photo.Share(caption, "Pelling", 1920, 1280, JpegFile, large ?? new ImageFile(Webp, "image/webp"), Guid.NewGuid(), "Asha", captain, Clock.Now);

    [Fact]
    public void A_captain_s_photo_goes_straight_into_the_gallery()
    {
        var photo = Share(captain: true).Value;
        Assert.Equal(PhotoStatus.Published, photo.Status);
        Assert.Equal(Clock.Now, photo.PublishedAt);
    }

    [Fact]
    public void A_rider_s_photo_waits_for_a_captain()
    {
        var photo = Share().Value;
        Assert.Equal(PhotoStatus.PendingReview, photo.Status);
        Assert.Null(photo.PublishedAt);

        photo.Publish(Clock.Now.AddHours(1));
        Assert.Equal(PhotoStatus.Published, photo.Status);
        Assert.Equal(Clock.Now.AddHours(1), photo.PublishedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_photo_needs_a_caption(string caption) =>
        Assert.Equal(CommunityErrors.InvalidCaption, Share(caption: caption).Error);

    [Fact]
    public void Files_are_recognised_by_their_bytes_not_by_what_the_client_says()
    {
        Assert.Equal(CommunityErrors.UnsupportedImage, Share(large: new ImageFile("<svg onload=alert(1)>"u8.ToArray(), "image/webp")).Error);
        Assert.Equal(CommunityErrors.UnsupportedImage, Share(large: new ImageFile(Jpeg, "image/webp")).Error);
        Assert.Equal(CommunityErrors.ImageMissing, Share(large: new ImageFile([], "image/jpeg")).Error);
    }

    [Fact]
    public void Oversized_files_are_refused()
    {
        var big = new byte[Photo.MaxLargeBytes + 1];
        Jpeg.CopyTo(big, 0);
        Assert.Equal("community.image_too_large", Share(large: new ImageFile(big, "image/jpeg")).Error.Code);
    }

    [Fact]
    public void Only_the_rider_who_shared_it_or_a_captain_can_remove_a_photo()
    {
        var photo = Share().Value;
        Assert.True(photo.CanBeRemovedBy(photo.UploadedBy, isCaptain: false));
        Assert.True(photo.CanBeRemovedBy(Guid.NewGuid(), isCaptain: true));
        Assert.False(photo.CanBeRemovedBy(Guid.NewGuid(), isCaptain: false));
    }

    [Fact]
    public async Task Sharing_stores_both_sizes_with_the_photo()
    {
        var repo = new InMemoryPhotos();
        var uow = new CountingUnitOfWork();

        var result = await new SharePhotoHandler(repo, uow, Clock).HandleAsync(
            new SharePhotoCommand("Fog on the Teesta", null, 1600, 1067, JpegFile, JpegFile, new Viewer(Guid.NewGuid(), "Vikram", false)),
            CancellationToken.None);

        Assert.Equal("PendingReview", result.Value.Status);
        Assert.Equal([ImageVariant.Thumb, ImageVariant.Large], repo.Images.Select(i => i.Variant));
        Assert.Equal(1, uow.Commits);
    }

    [Fact]
    public async Task Another_rider_cannot_remove_a_photo()
    {
        var repo = new InMemoryPhotos();
        var photo = Share().Value;
        repo.Add(photo, []);

        var result = await new RemovePhotoHandler(repo, new CountingUnitOfWork())
            .HandleAsync(new RemovePhotoCommand(photo.Id, new Viewer(Guid.NewGuid(), "Someone", false)), CancellationToken.None);

        Assert.Equal(CommunityErrors.NotYourPhoto, result.Error);
        Assert.Contains(photo, repo.Photos);
    }

    internal sealed class InMemoryPhotos : IPhotoRepository
    {
        public List<Photo> Photos { get; } = [];
        public List<PhotoImage> Images { get; } = [];
        public Task<Photo?> GetAsync(Guid photoId, CancellationToken cancellationToken) => Task.FromResult(Photos.SingleOrDefault(p => p.Id == photoId));
        public void Add(Photo photo, IReadOnlyList<PhotoImage> images) { Photos.Add(photo); Images.AddRange(images); }
        public void Remove(Photo photo) => Photos.Remove(photo);
    }
}
