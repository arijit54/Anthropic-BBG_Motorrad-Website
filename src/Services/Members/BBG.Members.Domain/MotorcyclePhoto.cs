using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

/// <summary>The two sizes a bike's photo is kept in. Browsers make both before uploading.</summary>
public enum PhotoVariant
{
    /// <summary>For rider cards: at most 640 px on the long edge.</summary>
    Thumb,

    /// <summary>For the showcase: at most 1920 px on the long edge.</summary>
    Large
}

/// <summary>An image file as uploaded: its bytes and what they are.</summary>
public sealed record ImageFile(byte[] Data, string ContentType);

/// <summary>
/// The stored bytes of one size of one bike photo. Kept apart from <see cref="Motorcycle"/> so a profile never loads them.
/// A new photo gets a new id, so its address never changes what it shows and browsers may cache it for good.
/// </summary>
public sealed class MotorcyclePhoto
{
    public const int MaxThumbBytes = 400 * 1024;
    public const int MaxLargeBytes = 2 * 1024 * 1024;
    public const int MaxLargeEdge = 1920;

    private MotorcyclePhoto() { } // EF Core

    private MotorcyclePhoto(Guid photoId, Guid memberId, PhotoVariant variant, ImageFile file)
    {
        PhotoId = photoId;
        MemberId = memberId;
        Variant = variant;
        ContentType = file.ContentType;
        Data = file.Data;
    }

    public Guid PhotoId { get; private set; }

    /// <summary>The rider whose bike it shows: their profile being public decides whether the photo may be cached publicly.</summary>
    public Guid MemberId { get; private set; }
    public PhotoVariant Variant { get; private set; }
    public string ContentType { get; private set; } = string.Empty;
    public byte[] Data { get; private set; } = [];

    /// <summary>Checks both sizes and returns them, ready to store under a fresh photo id.</summary>
    public static Result<IReadOnlyList<MotorcyclePhoto>> Create(Guid memberId, ImageFile thumb, ImageFile large)
    {
        var check = Validate(thumb, MaxThumbBytes);
        if (check.IsFailure) return check.Error;
        check = Validate(large, MaxLargeBytes);
        if (check.IsFailure) return check.Error;

        var id = Guid.NewGuid();
        return Result<IReadOnlyList<MotorcyclePhoto>>.Success(
            [new MotorcyclePhoto(id, memberId, PhotoVariant.Thumb, thumb), new MotorcyclePhoto(id, memberId, PhotoVariant.Large, large)]);
    }

    /// <summary>Accepts only the formats browsers encode, recognised by their first bytes rather than by what the client says.</summary>
    private static Result Validate(ImageFile? file, int maxBytes)
    {
        if (file?.Data is null || file.Data.Length == 0) return MemberErrors.ImageMissing;
        if (file.Data.Length > maxBytes) return MemberErrors.ImageTooLarge(maxBytes);
        return Sniff(file.Data) == file.ContentType ? Result.Success() : MemberErrors.UnsupportedImage;
    }

    public static string? Sniff(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        return null;
    }
}
