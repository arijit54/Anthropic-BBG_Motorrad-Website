using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Domain;

namespace BBG.Gear.Application.UseCases;

/// <summary>The public gear page: approved listings, newest first.</summary>
public sealed record BrowseGearQuery(GearFilter Filter) : IQuery<IReadOnlyList<GearListingSummaryDto>>;

/// <summary>Listings waiting for a captain, oldest first.</summary>
public sealed record ListPendingQuery : IQuery<IReadOnlyList<GearListingSummaryDto>>;

/// <summary>Everything a rider listed, whatever its state.</summary>
public sealed record ListMyListingsQuery(Guid MemberId) : IQuery<IReadOnlyList<GearListingSummaryDto>>;

/// <summary>Listings a rider showed interest in.</summary>
public sealed record ListMyInterestsQuery(Guid MemberId) : IQuery<IReadOnlyList<GearListingSummaryDto>>;

internal sealed class ListingQueries(IGearReadModel read) :
    IQueryHandler<BrowseGearQuery, IReadOnlyList<GearListingSummaryDto>>,
    IQueryHandler<ListPendingQuery, IReadOnlyList<GearListingSummaryDto>>,
    IQueryHandler<ListMyListingsQuery, IReadOnlyList<GearListingSummaryDto>>,
    IQueryHandler<ListMyInterestsQuery, IReadOnlyList<GearListingSummaryDto>>
{
    public async Task<Result<IReadOnlyList<GearListingSummaryDto>>> HandleAsync(BrowseGearQuery query, CancellationToken cancellationToken)
    {
        var search = query.Filter.Search?.Trim();
        var filter = query.Filter with { Search = string.IsNullOrEmpty(search) ? null : search[..Math.Min(search.Length, 60)] };
        return Result<IReadOnlyList<GearListingSummaryDto>>.Success(await read.ListApprovedAsync(filter, 120, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<GearListingSummaryDto>>> HandleAsync(ListPendingQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<GearListingSummaryDto>>.Success(await read.ListByStatusAsync(ListingStatus.PendingReview, 100, cancellationToken));

    public async Task<Result<IReadOnlyList<GearListingSummaryDto>>> HandleAsync(ListMyListingsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<GearListingSummaryDto>>.Success(await read.ListByOwnerAsync(query.MemberId, cancellationToken));

    public async Task<Result<IReadOnlyList<GearListingSummaryDto>>> HandleAsync(ListMyInterestsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<GearListingSummaryDto>>.Success(await read.ListInterestedByAsync(query.MemberId, cancellationToken));
}

/// <summary>One listing. Anyone sees an approved one; the owner and captains also see it while pending, rejected or closed.</summary>
public sealed record GetListingQuery(Guid ListingId, Viewer? Viewer) : IQuery<GearListingDto>;

internal sealed class GetListingHandler(IGearListingRepository listings, IGearInterestRepository interests, IGearReadModel read)
    : IQueryHandler<GetListingQuery, GearListingDto>
{
    public async Task<Result<GearListingDto>> HandleAsync(GetListingQuery query, CancellationToken cancellationToken)
    {
        var l = await listings.GetAsync(query.ListingId, cancellationToken);
        if (l is null) return GearErrors.ListingNotFound;

        var viewer = query.Viewer;
        var canManage = viewer is not null && l.CanBeManagedBy(viewer.MemberId, viewer.IsCaptain);
        if (!l.IsPublic && !canManage) return GearErrors.ListingNotFound;

        var mine = viewer is not null && viewer.MemberId == l.OwnerId;
        var interest = viewer is null || mine ? null : await interests.FindAsync(l.Id, viewer.MemberId, cancellationToken);
        var count = await read.CountInterestsAsync(l.Id, cancellationToken);

        return new GearListingDto(
            l.Id, l.Title, l.Description, l.Category.ToString(), l.Condition.ToString(), l.Size, l.City,
            l.RentPerDay, l.Deposit, l.SalePrice,
            [.. l.Photos.OrderBy(p => p.AddedAt).Select(p => new GearPhotoDto(p.Id, p.Width, p.Height))],
            l.OwnerName, l.Status.ToString(), canManage ? l.RejectionReason : null, l.CreatedAt, l.UpdatedAt,
            count, mine, canManage, interest is null ? null : new MyInterestDto(interest.Message, interest.CreatedAt));
    }
}

/// <summary>Who is interested, with their numbers: for the owner (and captains) only.</summary>
public sealed record ListInterestsQuery(Guid ListingId, Viewer Viewer) : IQuery<IReadOnlyList<GearInterestDto>>;

internal sealed class ListInterestsHandler(IGearListingRepository listings, IGearReadModel read)
    : IQueryHandler<ListInterestsQuery, IReadOnlyList<GearInterestDto>>
{
    public async Task<Result<IReadOnlyList<GearInterestDto>>> HandleAsync(ListInterestsQuery query, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(query.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;
        if (!listing.CanBeManagedBy(query.Viewer.MemberId, query.Viewer.IsCaptain)) return GearErrors.NotYourListing;
        return Result<IReadOnlyList<GearInterestDto>>.Success(await read.ListInterestsAsync(listing.Id, cancellationToken));
    }
}

public sealed record GetPhotoImageQuery(Guid PhotoId, ImageVariant Variant) : IQuery<ImageDto>;

internal sealed class GetPhotoImageHandler(IGearReadModel read) : IQueryHandler<GetPhotoImageQuery, ImageDto>
{
    public async Task<Result<ImageDto>> HandleAsync(GetPhotoImageQuery query, CancellationToken cancellationToken) =>
        await read.GetImageAsync(query.PhotoId, query.Variant, cancellationToken) is { } image ? image : GearErrors.PhotoNotFound;
}
