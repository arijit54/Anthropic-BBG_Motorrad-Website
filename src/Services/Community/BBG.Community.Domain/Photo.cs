using BBG.BuildingBlocks.Common.Results;

namespace BBG.Community.Domain;

public enum PhotoStatus
{
    /// <summary>Shared by a rider; a captain looks at it before the public sees it.</summary>
    PendingReview,
    Published
}

/// <summary>The two sizes every photo is stored in. Browsers make both before uploading.</summary>
public enum ImageVariant
{
    /// <summary>For the grid: at most 640 px on the long edge.</summary>
    Thumb,

    /// <summary>For full-screen viewing: at most 1920 px on the long edge.</summary>
    Large
}

/// <summary>An image file as uploaded: its bytes and what they are.</summary>
public sealed record ImageFile(byte[] Data, string ContentType);

/// <summary>
/// A photograph in the club gallery. Captains' photos are published straight away; riders' photos wait for a
/// captain, so the public gallery only ever shows what the club has seen.
/// </summary>
public sealed class Photo
{
    public const int MaxCaptionLength = 200;
    public const int MaxPlaceLength = 80;
    public const int MaxThumbBytes = 400 * 1024;
    public const int MaxLargeBytes = 2 * 1024 * 1024;
    public const int MaxThumbEdge = 640;
    public const int MaxLargeEdge = 1920;

    private Photo() { } // EF Core

    public Guid Id { get; private set; }
    public string Caption { get; private set; } = string.Empty;
    public string? Place { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public Guid UploadedBy { get; private set; }
    public string UploaderName { get; private set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; private set; }
    public PhotoStatus Status { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }

    public static Result<Photo> Share(
        string caption, string? place, int width, int height, ImageFile thumb, ImageFile large,
        Guid uploadedBy, string uploaderName, bool byCaptain, DateTimeOffset now)
    {
        caption = caption?.Trim() ?? string.Empty;
        place = string.IsNullOrWhiteSpace(place) ? null : place.Trim();
        if (caption.Length is < 1 or > MaxCaptionLength) return CommunityErrors.InvalidCaption;
        if (place is { Length: > MaxPlaceLength }) return CommunityErrors.InvalidPlace;
        if (width is < 1 or > MaxLargeEdge || height is < 1 or > MaxLargeEdge) return CommunityErrors.InvalidImageSize;

        var check = ImageCheck.Validate(thumb, MaxThumbBytes);
        if (check.IsFailure) return check.Error;
        check = ImageCheck.Validate(large, MaxLargeBytes);
        if (check.IsFailure) return check.Error;

        var name = uploaderName?.Trim();
        name = string.IsNullOrEmpty(name) ? "BBG rider" : name[..Math.Min(name.Length, 80)];

        return new Photo
        {
            Id = Guid.NewGuid(),
            Caption = caption,
            Place = place,
            Width = width,
            Height = height,
            UploadedBy = uploadedBy,
            UploaderName = name,
            UploadedAt = now,
            Status = byCaptain ? PhotoStatus.Published : PhotoStatus.PendingReview,
            PublishedAt = byCaptain ? now : null
        };
    }

    public void Publish(DateTimeOffset now)
    {
        if (Status == PhotoStatus.Published) return;
        Status = PhotoStatus.Published;
        PublishedAt = now;
    }

    public Result Edit(string caption, string? place)
    {
        caption = caption?.Trim() ?? string.Empty;
        place = string.IsNullOrWhiteSpace(place) ? null : place.Trim();
        if (caption.Length is < 1 or > MaxCaptionLength) return CommunityErrors.InvalidCaption;
        if (place is { Length: > MaxPlaceLength }) return CommunityErrors.InvalidPlace;
        Caption = caption;
        Place = place;
        return Result.Success();
    }

    /// <summary>The rider who shared it may take it down; captains may take any photo down.</summary>
    public bool CanBeRemovedBy(Guid memberId, bool isCaptain) => isCaptain || memberId == UploadedBy;
}

/// <summary>The stored bytes of one size of one photo. Kept apart from <see cref="Photo"/> so lists never load them.</summary>
public sealed class PhotoImage
{
    private PhotoImage() { } // EF Core

    public PhotoImage(Guid photoId, ImageVariant variant, ImageFile file)
    {
        PhotoId = photoId;
        Variant = variant;
        ContentType = file.ContentType;
        Data = file.Data;
    }

    public Guid PhotoId { get; private set; }
    public ImageVariant Variant { get; private set; }
    public string ContentType { get; private set; } = string.Empty;
    public byte[] Data { get; private set; } = [];
}

/// <summary>Accepts only the formats browsers encode, recognised by their first bytes rather than by what the client says.</summary>
public static class ImageCheck
{
    public static Result Validate(ImageFile? file, int maxBytes)
    {
        if (file?.Data is null || file.Data.Length == 0) return CommunityErrors.ImageMissing;
        if (file.Data.Length > maxBytes) return CommunityErrors.ImageTooLarge(maxBytes);
        return Sniff(file.Data) == file.ContentType ? Result.Success() : CommunityErrors.UnsupportedImage;
    }

    public static string? Sniff(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        return null;
    }
}
