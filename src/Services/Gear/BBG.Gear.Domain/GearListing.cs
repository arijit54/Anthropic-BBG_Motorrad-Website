using BBG.BuildingBlocks.Common.Results;

namespace BBG.Gear.Domain;

public enum GearCategory { Helmet, Jacket, Pants, Gloves, Boots, RainGear, Protection, Luggage, Electronics, Other }

public enum GearCondition { New, LikeNew, Good, Fair }

public enum ListingStatus
{
    /// <summary>New or changed: a captain looks at it before anyone else sees it.</summary>
    PendingReview,

    /// <summary>Public: riders can show interest.</summary>
    Approved,

    /// <summary>A captain turned it down, with a reason; the owner can change it and send it again.</summary>
    Rejected,

    /// <summary>Rented out, sold or withdrawn: no longer offered.</summary>
    Closed
}

/// <summary>What the owner fills in. Prices are whole rupees; null means "not offered that way".</summary>
public sealed record ListingDetails(
    string Title, string? Description, GearCategory Category, GearCondition Condition, string? Size, string? City,
    int? RentPerDay, int? Deposit, int? SalePrice);

/// <summary>
/// A rider's gear offered to other riders, to rent, to buy, or either. Anyone may list; nothing is public until a
/// captain approves it, and any change by the owner sends it back for review.
/// </summary>
public sealed class GearListing
{
    public const int MaxTitleLength = 80;
    public const int MaxDescriptionLength = 1000;
    public const int MaxSizeLength = 20;
    public const int MaxCityLength = 60;
    public const int MaxReasonLength = 300;
    public const int MaxPrice = 1_000_000;
    public const int MaxPhotos = 4;

    private readonly List<GearPhoto> _photos = [];

    private GearListing() { } // EF Core

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string OwnerName { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public GearCategory Category { get; private set; }
    public GearCondition Condition { get; private set; }
    public string? Size { get; private set; }
    public string? City { get; private set; }
    public int? RentPerDay { get; private set; }
    public int? Deposit { get; private set; }
    public int? SalePrice { get; private set; }
    public ListingStatus Status { get; private set; }
    public string? RejectionReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public IReadOnlyList<GearPhoto> Photos => _photos;

    public bool IsPublic => Status == ListingStatus.Approved;

    public static Result<GearListing> Create(ListingDetails details, Guid ownerId, string ownerName, DateTimeOffset now)
    {
        var listing = new GearListing
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            OwnerName = CleanName(ownerName),
            Status = ListingStatus.PendingReview,
            CreatedAt = now
        };
        var applied = listing.Apply(details, now);
        return applied.IsFailure ? applied.Error : listing;
    }

    public bool CanBeManagedBy(Guid memberId, bool isCaptain) => isCaptain || memberId == OwnerId;

    /// <summary>The owner changed the details: back to the captains, unless it is closed.</summary>
    public Result Edit(ListingDetails details, DateTimeOffset now)
    {
        if (Status == ListingStatus.Closed) return GearErrors.Closed;
        var applied = Apply(details, now);
        if (applied.IsSuccess) SendForReview();
        return applied;
    }

    public Result AddPhoto(GearPhoto photo, DateTimeOffset now)
    {
        if (Status == ListingStatus.Closed) return GearErrors.Closed;
        if (_photos.Count >= MaxPhotos) return GearErrors.TooManyPhotos;
        _photos.Add(photo);
        UpdatedAt = now;
        SendForReview();
        return Result.Success();
    }

    /// <summary>Removing a photo shows nothing new, so an approved listing stays approved.</summary>
    public Result<GearPhoto> RemovePhoto(Guid photoId, DateTimeOffset now)
    {
        var photo = _photos.FirstOrDefault(p => p.Id == photoId);
        if (photo is null) return GearErrors.PhotoNotFound;
        _photos.Remove(photo);
        UpdatedAt = now;
        return photo;
    }

    public Result Approve(DateTimeOffset now)
    {
        if (Status != ListingStatus.PendingReview) return GearErrors.NotPending;
        Status = ListingStatus.Approved;
        RejectionReason = null;
        ApprovedAt = now;
        return Result.Success();
    }

    public Result Reject(string reason, DateTimeOffset now)
    {
        if (Status != ListingStatus.PendingReview) return GearErrors.NotPending;
        reason = reason?.Trim() ?? string.Empty;
        if (reason.Length is < 1 or > MaxReasonLength) return GearErrors.InvalidRejectionReason;
        Status = ListingStatus.Rejected;
        RejectionReason = reason;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Rented out, sold or withdrawn. Final: a new listing is the way to offer it again.</summary>
    public void Close(DateTimeOffset now)
    {
        if (Status == ListingStatus.Closed) return;
        Status = ListingStatus.Closed;
        UpdatedAt = now;
    }

    private void SendForReview()
    {
        if (Status is ListingStatus.Approved or ListingStatus.Rejected)
        {
            Status = ListingStatus.PendingReview;
            RejectionReason = null;
        }
    }

    private Result Apply(ListingDetails d, DateTimeOffset now)
    {
        var title = d.Title?.Trim() ?? string.Empty;
        var description = Clean(d.Description);
        var size = Clean(d.Size);
        var city = Clean(d.City);

        if (title.Length is < 3 or > MaxTitleLength) return GearErrors.InvalidTitle;
        if (description is { Length: > MaxDescriptionLength }) return GearErrors.InvalidDescription;
        if (!Enum.IsDefined(d.Category)) return GearErrors.InvalidCategory;
        if (!Enum.IsDefined(d.Condition)) return GearErrors.InvalidCondition;
        if (size is { Length: > MaxSizeLength }) return GearErrors.InvalidSize;
        if (city is { Length: > MaxCityLength }) return GearErrors.InvalidCity;
        if (d.RentPerDay is null && d.SalePrice is null) return GearErrors.NoPrice;
        if (!ValidPrice(d.RentPerDay) || !ValidPrice(d.SalePrice)) return GearErrors.InvalidPrice;
        if (d.Deposit is { } deposit && (d.RentPerDay is null || deposit is < 0 or > MaxPrice)) return GearErrors.InvalidDeposit;

        Title = title;
        Description = description;
        Category = d.Category;
        Condition = d.Condition;
        Size = size;
        City = city;
        RentPerDay = d.RentPerDay;
        Deposit = d.Deposit is 0 ? null : d.Deposit;
        SalePrice = d.SalePrice;
        UpdatedAt = now;
        return Result.Success();
    }

    private static bool ValidPrice(int? price) => price is null or (>= 1 and <= MaxPrice);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static string CleanName(string? name)
    {
        name = name?.Trim();
        return string.IsNullOrEmpty(name) ? "BBG rider" : name[..Math.Min(name.Length, 80)];
    }
}
