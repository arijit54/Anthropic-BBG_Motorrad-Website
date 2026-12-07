using BBG.Contracts.Gear;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Application.UseCases;
using BBG.Gear.Domain;
using BBG.Testing;

namespace BBG.Gear.UnitTests;

public class GearTests
{
    private static readonly Viewer Owner = new(Guid.NewGuid(), "Asha Roy", false);
    private static readonly Viewer Rider = new(Guid.NewGuid(), "Dev Sen", false);
    private static readonly Viewer Stranger = new(Guid.NewGuid(), "Someone Else", false);
    private static readonly Viewer Captain = new(Guid.NewGuid(), "Captain", true);

    private readonly InMemoryListings _listings = new();
    private readonly InMemoryInterests _interests = new();
    private readonly FakeMembers _members = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly FixedClock _clock = FixedClock.At(2026, 12, 7);

    public GearTests() => _members.Contacts[Rider.MemberId] = new RiderContact("Dev Sen", "+91 98300 11111");

    private static ListingDetails Jacket(int? rent = 300, int? sale = null, int? deposit = 2000) =>
        new("Rynox Air GT jacket", "Size L, worn on two trips.", GearCategory.Jacket, GearCondition.LikeNew, "L", "Kolkata", rent, deposit, sale);

    private async Task<GearListing> ListAsync(ListingDetails? details = null)
    {
        var id = await new CreateListingHandler(_listings, new CountingUnitOfWork(), _clock)
            .HandleAsync(new CreateListingCommand(details ?? Jacket(), Owner), CancellationToken.None);
        return _listings.Items.Single(l => l.Id == id.Value);
    }

    private Task Approve(GearListing l) =>
        new ApproveListingHandler(_listings, _outbox, new CountingUnitOfWork(), _clock).HandleAsync(new ApproveListingCommand(l.Id), CancellationToken.None);

    private Task<BBG.BuildingBlocks.Common.Results.Result> Interest(GearListing l, Viewer v, string? message = "Free on Saturday?") =>
        new ShowInterestHandler(_listings, _interests, _members, _outbox, new CountingUnitOfWork(), _clock)
            .HandleAsync(new ShowInterestCommand(l.Id, message, v), CancellationToken.None);

    private Task<BBG.BuildingBlocks.Common.Results.Result<GearListingDto>> View(GearListing l, Viewer? v) =>
        new GetListingHandler(_listings, _interests, new NoReadModel(_interests)).HandleAsync(new GetListingQuery(l.Id, v), CancellationToken.None);

    // ---------- Listing ----------

    [Fact]
    public async Task Anyone_can_list_but_it_waits_for_a_captain_and_only_the_owner_and_captains_see_it()
    {
        var listing = await ListAsync();

        Assert.Equal(ListingStatus.PendingReview, listing.Status);
        Assert.Equal(GearErrors.ListingNotFound, (await View(listing, null)).Error);
        Assert.Equal(GearErrors.ListingNotFound, (await View(listing, Rider)).Error);
        Assert.True((await View(listing, Owner)).Value.IsMine);
        Assert.True((await View(listing, Captain)).Value.CanManage);
    }

    [Theory]
    [InlineData(null, null, null, "gear.no_price")]
    [InlineData(0, null, null, "gear.invalid_price")]
    [InlineData(null, 5000, 1000, "gear.invalid_deposit")] // a deposit only makes sense for a rental
    public async Task A_listing_needs_a_sensible_price(int? rent, int? sale, int? deposit, string code)
    {
        var result = await new CreateListingHandler(_listings, new CountingUnitOfWork(), _clock)
            .HandleAsync(new CreateListingCommand(Jacket(rent, sale, deposit), Owner), CancellationToken.None);
        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public async Task Approval_makes_it_public_and_tells_the_owner()
    {
        var listing = await ListAsync();
        await Approve(listing);

        Assert.True(listing.IsPublic);
        Assert.True((await View(listing, null)).IsSuccess);
        Assert.Equal(Owner.MemberId, _outbox.Single<GearListingApproved>().OwnerId);
    }

    [Fact]
    public async Task Rejection_needs_a_reason_which_the_owner_sees_and_editing_sends_it_back_for_review()
    {
        var listing = await ListAsync();
        var reject = new RejectListingHandler(_listings, _outbox, new CountingUnitOfWork(), _clock);

        Assert.Equal(GearErrors.InvalidRejectionReason, await reject.HandleAsync(new RejectListingCommand(listing.Id, " "), CancellationToken.None) is { } r ? r.Error : null);
        await reject.HandleAsync(new RejectListingCommand(listing.Id, "Add a photo of the label, please."), CancellationToken.None);

        Assert.Equal(ListingStatus.Rejected, listing.Status);
        Assert.Equal("Add a photo of the label, please.", (await View(listing, Owner)).Value.RejectionReason);
        Assert.Equal("Add a photo of the label, please.", _outbox.Single<GearListingRejected>().Reason);

        await new EditListingHandler(_listings, new CountingUnitOfWork(), _clock)
            .HandleAsync(new EditListingCommand(listing.Id, Jacket(rent: 250), Owner), CancellationToken.None);
        Assert.Equal(ListingStatus.PendingReview, listing.Status);
        Assert.Null(listing.RejectionReason);
    }

    [Fact]
    public async Task Changing_an_approved_listing_or_adding_a_photo_takes_it_off_the_public_page_until_reviewed_again()
    {
        var listing = await ListAsync();
        await Approve(listing);

        var add = new AddPhotoHandler(_listings, new CountingUnitOfWork(), _clock);
        var photo = await add.HandleAsync(new AddPhotoCommand(listing.Id, 1200, 900, Images.Jpeg(), Images.Jpeg(), Owner), CancellationToken.None);

        Assert.True(photo.IsSuccess);
        Assert.Equal(2, _listings.Images.Count);
        Assert.Equal(ListingStatus.PendingReview, listing.Status);

        await Approve(listing);
        await new RemovePhotoHandler(_listings, new CountingUnitOfWork(), _clock)
            .HandleAsync(new RemovePhotoCommand(listing.Id, photo.Value.Id, Owner), CancellationToken.None);
        Assert.Empty(listing.Photos);
        Assert.True(listing.IsPublic); // taking a photo away shows nothing new
    }

    [Fact]
    public async Task Only_the_owner_or_a_captain_can_change_or_close_a_listing_and_at_most_four_photos()
    {
        var listing = await ListAsync();
        var edit = new EditListingHandler(_listings, new CountingUnitOfWork(), _clock);
        Assert.Equal(GearErrors.NotYourListing, (await edit.HandleAsync(new EditListingCommand(listing.Id, Jacket(), Stranger), CancellationToken.None)).Error);

        var add = new AddPhotoHandler(_listings, new CountingUnitOfWork(), _clock);
        for (var i = 0; i < GearListing.MaxPhotos; i++)
            Assert.True((await add.HandleAsync(new AddPhotoCommand(listing.Id, 800, 600, Images.Jpeg(), Images.Jpeg(), Owner), CancellationToken.None)).IsSuccess);
        Assert.Equal(GearErrors.TooManyPhotos, (await add.HandleAsync(new AddPhotoCommand(listing.Id, 800, 600, Images.Jpeg(), Images.Jpeg(), Owner), CancellationToken.None)).Error);

        await new CloseListingHandler(_listings, new CountingUnitOfWork(), _clock).HandleAsync(new CloseListingCommand(listing.Id, Captain), CancellationToken.None);
        Assert.Equal(ListingStatus.Closed, listing.Status);
        Assert.Equal(GearErrors.Closed, (await edit.HandleAsync(new EditListingCommand(listing.Id, Jacket(), Owner), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_photo_must_really_be_an_image()
    {
        var listing = await ListAsync();
        var fake = new ImageFile("<svg/>"u8.ToArray(), "image/jpeg");
        var result = await new AddPhotoHandler(_listings, new CountingUnitOfWork(), _clock)
            .HandleAsync(new AddPhotoCommand(listing.Id, 800, 600, fake, fake, Owner), CancellationToken.None);
        Assert.Equal(GearErrors.UnsupportedImage, result.Error);
    }

    // ---------- Interest ----------

    [Fact]
    public async Task Showing_interest_records_the_riders_number_for_the_owner_and_notifies_them_once()
    {
        var listing = await ListAsync();
        await Approve(listing);

        Assert.True((await Interest(listing, Rider)).IsSuccess);
        Assert.True((await Interest(listing, Rider, "Can I try it on first?")).IsSuccess); // updates, no second notice

        var interest = Assert.Single(_interests.Items);
        Assert.Equal("+91 98300 11111", interest.PhoneNumber);
        Assert.Equal("Can I try it on first?", interest.Message);
        var notice = _outbox.Single<GearInterestShown>();
        Assert.Equal((Owner.MemberId, "Dev Sen"), (notice.OwnerId, notice.InterestedName));

        var seen = await View(listing, Rider);
        Assert.Equal("Can I try it on first?", seen.Value.MyInterest!.Message);
        Assert.Equal(1, seen.Value.InterestCount);
    }

    [Fact]
    public async Task Only_the_owner_and_captains_see_who_is_interested()
    {
        var listing = await ListAsync();
        await Approve(listing);
        await Interest(listing, Rider);

        var list = new ListInterestsHandler(_listings, new NoReadModel(_interests));
        Assert.Equal(GearErrors.NotYourListing, (await list.HandleAsync(new ListInterestsQuery(listing.Id, Stranger), CancellationToken.None)).Error);
        Assert.Equal("+91 98300 11111", Assert.Single((await list.HandleAsync(new ListInterestsQuery(listing.Id, Owner), CancellationToken.None)).Value).PhoneNumber);
    }

    [Fact]
    public async Task No_interest_in_unapproved_listings_your_own_listing_or_without_a_rider_profile()
    {
        var listing = await ListAsync();
        Assert.Equal(GearErrors.ListingNotFound, (await Interest(listing, Rider)).Error);

        await Approve(listing);
        Assert.Equal(GearErrors.OwnListing, (await Interest(listing, Owner)).Error);
        Assert.Equal(GearErrors.ProfileRequired, (await Interest(listing, Stranger)).Error);

        _members.Down = true;
        Assert.Equal("gear.dependency_unavailable", (await Interest(listing, Rider)).Error!.Code);
        Assert.Empty(_interests.Items);
    }

    [Fact]
    public async Task Withdrawing_interest_removes_the_riders_number_from_the_owners_list()
    {
        var listing = await ListAsync();
        await Approve(listing);
        await Interest(listing, Rider);

        await new WithdrawInterestHandler(_interests, new CountingUnitOfWork())
            .HandleAsync(new WithdrawInterestCommand(listing.Id, Rider), CancellationToken.None);
        Assert.Empty(_interests.Items);
    }

    /// <summary>Just enough of the read model for these tests: interest counts and lists from the in-memory store.</summary>
    private sealed class NoReadModel(InMemoryInterests interests) : IGearReadModel
    {
        public Task<int> CountInterestsAsync(Guid listingId, CancellationToken ct) => Task.FromResult(interests.Items.Count(i => i.ListingId == listingId));
        public Task<IReadOnlyList<GearInterestDto>> ListInterestsAsync(Guid listingId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GearInterestDto>>([.. interests.Items.Where(i => i.ListingId == listingId)
                .Select(i => new GearInterestDto(i.Id, i.MemberName, i.PhoneNumber, i.Message, i.CreatedAt))]);
        public Task<IReadOnlyList<GearListingSummaryDto>> ListApprovedAsync(GearFilter f, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<GearListingSummaryDto>> ListByStatusAsync(ListingStatus s, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<GearListingSummaryDto>> ListByOwnerAsync(Guid o, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<GearListingSummaryDto>> ListInterestedByAsync(Guid m, CancellationToken ct) => throw new NotSupportedException();
        public Task<ImageDto?> GetImageAsync(Guid p, ImageVariant v, CancellationToken ct) => throw new NotSupportedException();
    }
}
