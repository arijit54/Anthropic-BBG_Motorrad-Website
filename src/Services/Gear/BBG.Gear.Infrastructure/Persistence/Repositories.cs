using BBG.Gear.Application.Abstractions;
using BBG.Gear.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Gear.Infrastructure.Persistence;

internal sealed class GearListingRepository(GearDbContext db) : IGearListingRepository
{
    public Task<GearListing?> GetAsync(Guid listingId, CancellationToken cancellationToken) =>
        db.Listings.Include(l => l.Photos).SingleOrDefaultAsync(l => l.Id == listingId, cancellationToken);

    public void Add(GearListing listing) => db.Listings.Add(listing);
    public void AddImages(IEnumerable<GearPhotoImage> images) => db.PhotoImages.AddRange(images);
}

internal sealed class GearInterestRepository(GearDbContext db) : IGearInterestRepository
{
    public Task<GearInterest?> FindAsync(Guid listingId, Guid memberId, CancellationToken cancellationToken) =>
        db.Interests.SingleOrDefaultAsync(i => i.ListingId == listingId && i.MemberId == memberId, cancellationToken);

    public void Add(GearInterest interest) => db.Interests.Add(interest);
    public void Remove(GearInterest interest) => db.Interests.Remove(interest);
}

internal sealed class GearReadModel(GearDbContext db) : IGearReadModel
{
    public async Task<IReadOnlyList<GearListingSummaryDto>> ListApprovedAsync(GearFilter filter, int take, CancellationToken cancellationToken)
    {
        var query = db.Listings.AsNoTracking().Where(l => l.Status == ListingStatus.Approved);
        if (filter.Category is { } category) query = query.Where(l => l.Category == category);
        if (filter.Offer == "rent") query = query.Where(l => l.RentPerDay != null);
        if (filter.Offer == "sale") query = query.Where(l => l.SalePrice != null);
        if (filter.Search is { } search)
        {
            var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(l => EF.Functions.ILike(l.Title, pattern) || (l.Description != null && EF.Functions.ILike(l.Description, pattern)));
        }

        return await Summaries(query.OrderByDescending(l => l.ApprovedAt).ThenByDescending(l => l.Id).Take(take)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<GearListingSummaryDto>> ListByStatusAsync(ListingStatus status, int take, CancellationToken cancellationToken) =>
        await Summaries(db.Listings.AsNoTracking().Where(l => l.Status == status).OrderBy(l => l.UpdatedAt).Take(take)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<GearListingSummaryDto>> ListByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await Summaries(db.Listings.AsNoTracking().Where(l => l.OwnerId == ownerId).OrderByDescending(l => l.CreatedAt)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<GearListingSummaryDto>> ListInterestedByAsync(Guid memberId, CancellationToken cancellationToken)
    {
        var ids = db.Interests.Where(i => i.MemberId == memberId).Select(i => i.ListingId);
        return await Summaries(db.Listings.AsNoTracking().Where(l => ids.Contains(l.Id) && (l.Status == ListingStatus.Approved || l.Status == ListingStatus.Closed))
            .OrderByDescending(l => l.UpdatedAt)).ToListAsync(cancellationToken);
    }

    public Task<int> CountInterestsAsync(Guid listingId, CancellationToken cancellationToken) =>
        db.Interests.CountAsync(i => i.ListingId == listingId, cancellationToken);

    public async Task<IReadOnlyList<GearInterestDto>> ListInterestsAsync(Guid listingId, CancellationToken cancellationToken) =>
        await db.Interests.AsNoTracking().Where(i => i.ListingId == listingId).OrderByDescending(i => i.CreatedAt)
            .Select(i => new GearInterestDto(i.Id, i.MemberName, i.PhoneNumber, i.Message, i.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<ImageDto?> GetImageAsync(Guid photoId, ImageVariant variant, CancellationToken cancellationToken) =>
        await (from i in db.PhotoImages.AsNoTracking()
               join p in db.Photos on i.PhotoId equals p.Id
               join l in db.Listings on p.ListingId equals l.Id
               where i.PhotoId == photoId && i.Variant == variant
               select new ImageDto(i.Data, i.ContentType, l.Status == ListingStatus.Approved))
            .SingleOrDefaultAsync(cancellationToken);

    private IQueryable<GearListingSummaryDto> Summaries(IQueryable<GearListing> listings) =>
        listings.Select(l => new GearListingSummaryDto(
            l.Id, l.Title, l.Category.ToString(), l.Condition.ToString(), l.Size, l.City,
            l.RentPerDay, l.Deposit, l.SalePrice,
            db.Photos.Where(p => p.ListingId == l.Id).OrderBy(p => p.AddedAt).Select(p => (Guid?)p.Id).FirstOrDefault(),
            l.OwnerName, l.Status.ToString(), l.RejectionReason, l.CreatedAt, l.UpdatedAt,
            db.Interests.Count(i => i.ListingId == l.Id)));
}
