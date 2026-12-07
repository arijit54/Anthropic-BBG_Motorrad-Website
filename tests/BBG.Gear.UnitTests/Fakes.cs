using BBG.BuildingBlocks.Common.Results;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Domain;

namespace BBG.Gear.UnitTests;

internal sealed class InMemoryListings : IGearListingRepository
{
    public List<GearListing> Items { get; } = [];
    public List<GearPhotoImage> Images { get; } = [];
    public Task<GearListing?> GetAsync(Guid listingId, CancellationToken cancellationToken) => Task.FromResult(Items.FirstOrDefault(l => l.Id == listingId));
    public void Add(GearListing listing) => Items.Add(listing);
    public void AddImages(IEnumerable<GearPhotoImage> images) => Images.AddRange(images);
}

internal sealed class InMemoryInterests : IGearInterestRepository
{
    public List<GearInterest> Items { get; } = [];
    public Task<GearInterest?> FindAsync(Guid listingId, Guid memberId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(i => i.ListingId == listingId && i.MemberId == memberId));
    public void Add(GearInterest interest) => Items.Add(interest);
    public void Remove(GearInterest interest) => Items.Remove(interest);
}

internal sealed class FakeMembers : IMemberDirectory
{
    public Dictionary<Guid, RiderContact> Contacts { get; } = [];
    public bool Down { get; set; }
    public Task<Result<RiderContact?>> GetContactAsync(Guid memberId, CancellationToken cancellationToken) =>
        Task.FromResult(Down
            ? Result<RiderContact?>.Failure(GearErrors.DependencyUnavailable("members"))
            : Result<RiderContact?>.Success(Contacts.GetValueOrDefault(memberId)));
}

internal static class Images
{
    public static ImageFile Jpeg(int bytes = 64)
    {
        var data = new byte[bytes];
        data[0] = 0xFF; data[1] = 0xD8; data[2] = 0xFF;
        return new ImageFile(data, "image/jpeg");
    }
}
