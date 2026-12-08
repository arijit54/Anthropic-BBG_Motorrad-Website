using BBG.BuildingBlocks.Common.Results;
using BBG.Gear.Domain;

namespace BBG.Gear.Application.Abstractions;

public interface IGearListingRepository
{
    /// <summary>The listing with its photos (not their bytes).</summary>
    Task<GearListing?> GetAsync(Guid listingId, CancellationToken cancellationToken);
    void Add(GearListing listing);
    void AddImages(IEnumerable<GearPhotoImage> images);
}

public interface IGearInterestRepository
{
    Task<GearInterest?> FindAsync(Guid listingId, Guid memberId, CancellationToken cancellationToken);
    void Add(GearInterest interest);
    void Remove(GearInterest interest);
}

/// <summary>The rider's contact details from the Members service (null: no rider profile yet).</summary>
public interface IMemberDirectory
{
    Task<Result<RiderContact?>> GetContactAsync(Guid memberId, CancellationToken cancellationToken);
}

/// <summary>Who is asking, as the gateway's token says.</summary>
public sealed record Viewer(Guid MemberId, string Name, bool IsCaptain);

public sealed record GearFilter(GearCategory? Category, string? Offer, string? Search);

public sealed record GearPhotoDto(Guid Id, int Width, int Height);

public sealed record GearListingSummaryDto(
    Guid Id, string Title, string Category, string Condition, string? Size, string? City,
    int? RentPerDay, int? Deposit, int? SalePrice, Guid? CoverPhotoId, string OwnerName,
    string Status, string? RejectionReason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int InterestCount);

public sealed record MyInterestDto(string? Message, DateTimeOffset At);

public sealed record GearListingDto(
    Guid Id, string Title, string? Description, string Category, string Condition, string? Size, string? City,
    int? RentPerDay, int? Deposit, int? SalePrice, IReadOnlyList<GearPhotoDto> Photos,
    string OwnerName, string Status, string? RejectionReason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int InterestCount, bool IsMine, bool CanManage, MyInterestDto? MyInterest);

public sealed record GearInterestDto(Guid Id, string MemberName, string PhoneNumber, string? Message, DateTimeOffset CreatedAt);

public sealed record ImageDto(byte[] Data, string ContentType, bool Public);

public interface IGearReadModel
{
    Task<IReadOnlyList<GearListingSummaryDto>> ListApprovedAsync(GearFilter filter, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<GearListingSummaryDto>> ListByStatusAsync(ListingStatus status, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<GearListingSummaryDto>> ListByOwnerAsync(Guid ownerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GearListingSummaryDto>> ListInterestedByAsync(Guid memberId, CancellationToken cancellationToken);
    Task<int> CountInterestsAsync(Guid listingId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GearInterestDto>> ListInterestsAsync(Guid listingId, CancellationToken cancellationToken);
    Task<ImageDto?> GetImageAsync(Guid photoId, ImageVariant variant, CancellationToken cancellationToken);
}

/// <summary>Deletes everything this service stores about one member. Safe to repeat.</summary>
public interface IMemberDataEraser
{
    Task EraseAsync(Guid memberId, CancellationToken cancellationToken);
}
