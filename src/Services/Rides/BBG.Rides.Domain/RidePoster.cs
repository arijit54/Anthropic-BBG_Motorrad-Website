using BBG.BuildingBlocks.Common.Results;

namespace BBG.Rides.Domain;

/// <summary>The two sizes a ride's poster is kept in. The captain's browser makes both before uploading.</summary>
public enum PosterVariant
{
    /// <summary>For ride cards: at most 640 px on the long edge.</summary>
    Thumb,

    /// <summary>For the ride's page: at most 1920 px on the long edge.</summary>
    Large
}

/// <summary>An image file as uploaded: its bytes and what they are.</summary>
public sealed record ImageFile(byte[] Data, string ContentType);

/// <summary>
/// The stored bytes of one size of a ride's poster, kept apart from <see cref="Ride"/> so listing rides never loads them.
/// A new poster gets a new id, so the bytes behind an address never change and browsers may cache them for good.
/// </summary>
public sealed class RidePoster
{
    public const int MaxThumbBytes = 400 * 1024;
    public const int MaxLargeBytes = 2 * 1024 * 1024;
    public const int MaxEdge = 1920;

    private RidePoster() { } // EF Core

    private RidePoster(Guid posterId, Guid rideId, PosterVariant variant, ImageFile file)
    {
        PosterId = posterId;
        RideId = rideId;
        Variant = variant;
        ContentType = file.ContentType;
        Data = file.Data;
    }

    public Guid PosterId { get; private set; }
    public Guid RideId { get; private set; }
    public PosterVariant Variant { get; private set; }
    public string ContentType { get; private set; } = string.Empty;
    public byte[] Data { get; private set; } = [];

    /// <summary>Checks both sizes and returns them under one fresh poster id.</summary>
    public static Result<IReadOnlyList<RidePoster>> Create(Guid rideId, ImageFile thumb, ImageFile large)
    {
        var check = Validate(thumb, MaxThumbBytes);
        if (check.IsFailure) return check.Error;
        check = Validate(large, MaxLargeBytes);
        if (check.IsFailure) return check.Error;

        var id = Guid.NewGuid();
        return Result<IReadOnlyList<RidePoster>>.Success(
            [new RidePoster(id, rideId, PosterVariant.Thumb, thumb), new RidePoster(id, rideId, PosterVariant.Large, large)]);
    }

    /// <summary>Accepts only the formats browsers encode, recognised by their first bytes rather than by what the client says.</summary>
    private static Result Validate(ImageFile? file, int maxBytes)
    {
        if (file?.Data is null || file.Data.Length == 0) return RideErrors.PosterMissing;
        if (file.Data.Length > maxBytes) return RideErrors.PosterTooLarge(maxBytes);
        return Sniff(file.Data) == file.ContentType ? Result.Success() : RideErrors.UnsupportedPoster;
    }

    public static string? Sniff(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        return null;
    }
}
