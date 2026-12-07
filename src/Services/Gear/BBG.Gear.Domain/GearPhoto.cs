using BBG.BuildingBlocks.Common.Results;

namespace BBG.Gear.Domain;

/// <summary>The two sizes every photo is stored in. Browsers make both before uploading.</summary>
public enum ImageVariant { Thumb, Large }

/// <summary>An image file as uploaded: its bytes and what they are.</summary>
public sealed record ImageFile(byte[] Data, string ContentType);

/// <summary>A photo of a listed item. Its bytes are stored apart (<see cref="GearPhotoImage"/>) so lists never load them.</summary>
public sealed class GearPhoto
{
    public const int MaxThumbBytes = 400 * 1024;
    public const int MaxLargeBytes = 2 * 1024 * 1024;
    public const int MaxLargeEdge = 1920;

    private GearPhoto() { } // EF Core

    public Guid Id { get; private set; }
    public Guid ListingId { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }

    public static Result<(GearPhoto Photo, GearPhotoImage[] Images)> Create(
        Guid listingId, int width, int height, ImageFile thumb, ImageFile large, DateTimeOffset now)
    {
        if (width is < 1 or > MaxLargeEdge || height is < 1 or > MaxLargeEdge) return GearErrors.InvalidImageSize;
        var check = ImageCheck.Validate(thumb, MaxThumbBytes);
        if (check.IsFailure) return check.Error;
        check = ImageCheck.Validate(large, MaxLargeBytes);
        if (check.IsFailure) return check.Error;

        var photo = new GearPhoto { Id = Guid.NewGuid(), ListingId = listingId, Width = width, Height = height, AddedAt = now };
        return (photo, [new GearPhotoImage(photo.Id, ImageVariant.Thumb, thumb), new GearPhotoImage(photo.Id, ImageVariant.Large, large)]);
    }
}

/// <summary>The stored bytes of one size of one photo.</summary>
public sealed class GearPhotoImage
{
    private GearPhotoImage() { } // EF Core

    public GearPhotoImage(Guid photoId, ImageVariant variant, ImageFile file)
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
        if (file?.Data is null || file.Data.Length == 0) return GearErrors.ImageMissing;
        if (file.Data.Length > maxBytes) return GearErrors.ImageTooLarge(maxBytes);
        return Sniff(file.Data) == file.ContentType ? Result.Success() : GearErrors.UnsupportedImage;
    }

    public static string? Sniff(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        return null;
    }
}
