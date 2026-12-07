using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Gear;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Domain;

namespace BBG.Gear.Application.UseCases;

// ---------- The owner ----------

public sealed record CreateListingCommand(ListingDetails Details, Viewer Viewer) : ICommand<Guid>;

internal sealed class CreateListingHandler(IGearListingRepository listings, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CreateListingCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(CreateListingCommand command, CancellationToken cancellationToken)
    {
        var created = GearListing.Create(command.Details, command.Viewer.MemberId, command.Viewer.Name, clock.GetUtcNow());
        if (created.IsFailure) return created.Error;
        listings.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}

public sealed record EditListingCommand(Guid ListingId, ListingDetails Details, Viewer Viewer) : ICommand;

internal sealed class EditListingHandler(IGearListingRepository listings, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<EditListingCommand>
{
    public async Task<Result> HandleAsync(EditListingCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;
        if (!listing.CanBeManagedBy(command.Viewer.MemberId, command.Viewer.IsCaptain)) return GearErrors.NotYourListing;

        var edited = listing.Edit(command.Details, clock.GetUtcNow());
        if (edited.IsFailure) return edited;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record AddPhotoCommand(Guid ListingId, int Width, int Height, ImageFile Thumb, ImageFile Large, Viewer Viewer) : ICommand<GearPhotoDto>;

internal sealed class AddPhotoHandler(IGearListingRepository listings, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<AddPhotoCommand, GearPhotoDto>
{
    public async Task<Result<GearPhotoDto>> HandleAsync(AddPhotoCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;
        if (!listing.CanBeManagedBy(command.Viewer.MemberId, command.Viewer.IsCaptain)) return GearErrors.NotYourListing;

        var now = clock.GetUtcNow();
        var created = GearPhoto.Create(listing.Id, command.Width, command.Height, command.Thumb, command.Large, now);
        if (created.IsFailure) return created.Error;
        var (photo, images) = created.Value;

        var added = listing.AddPhoto(photo, now);
        if (added.IsFailure) return added.Error;
        listings.AddImages(images);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new GearPhotoDto(photo.Id, photo.Width, photo.Height);
    }
}

public sealed record RemovePhotoCommand(Guid ListingId, Guid PhotoId, Viewer Viewer) : ICommand;

internal sealed class RemovePhotoHandler(IGearListingRepository listings, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RemovePhotoCommand>
{
    public async Task<Result> HandleAsync(RemovePhotoCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;
        if (!listing.CanBeManagedBy(command.Viewer.MemberId, command.Viewer.IsCaptain)) return GearErrors.NotYourListing;

        var removed = listing.RemovePhoto(command.PhotoId, clock.GetUtcNow());
        if (removed.IsFailure) return Result.Success(); // already gone
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Rented out, sold or withdrawn: the owner (or a captain) closes the listing.</summary>
public sealed record CloseListingCommand(Guid ListingId, Viewer Viewer) : ICommand;

internal sealed class CloseListingHandler(IGearListingRepository listings, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CloseListingCommand>
{
    public async Task<Result> HandleAsync(CloseListingCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;
        if (!listing.CanBeManagedBy(command.Viewer.MemberId, command.Viewer.IsCaptain)) return GearErrors.NotYourListing;

        listing.Close(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- The captains ----------

public sealed record ApproveListingCommand(Guid ListingId) : ICommand;

internal sealed class ApproveListingHandler(IGearListingRepository listings, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ApproveListingCommand>
{
    public async Task<Result> HandleAsync(ApproveListingCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;

        var approved = listing.Approve(clock.GetUtcNow());
        if (approved.IsFailure) return approved;
        outbox.Enqueue(new GearListingApproved(listing.Id, listing.OwnerId, listing.Title));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record RejectListingCommand(Guid ListingId, string Reason) : ICommand;

internal sealed class RejectListingHandler(IGearListingRepository listings, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RejectListingCommand>
{
    public async Task<Result> HandleAsync(RejectListingCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null) return GearErrors.ListingNotFound;

        var rejected = listing.Reject(command.Reason, clock.GetUtcNow());
        if (rejected.IsFailure) return rejected;
        outbox.Enqueue(new GearListingRejected(listing.Id, listing.OwnerId, listing.Title, listing.RejectionReason!));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- Interested riders ----------

public sealed record ShowInterestCommand(Guid ListingId, string? Message, Viewer Viewer) : ICommand;

internal sealed class ShowInterestHandler(
    IGearListingRepository listings,
    IGearInterestRepository interests,
    IMemberDirectory members,
    IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ShowInterestCommand>
{
    public async Task<Result> HandleAsync(ShowInterestCommand command, CancellationToken cancellationToken)
    {
        var listing = await listings.GetAsync(command.ListingId, cancellationToken);
        if (listing is null || !listing.IsPublic) return GearErrors.ListingNotFound;
        if (listing.OwnerId == command.Viewer.MemberId) return GearErrors.OwnListing;

        var contact = await members.GetContactAsync(command.Viewer.MemberId, cancellationToken);
        if (contact.IsFailure) return contact.Error;
        if (contact.Value is null) return GearErrors.ProfileRequired;

        var now = clock.GetUtcNow();
        var existing = await interests.FindAsync(listing.Id, command.Viewer.MemberId, cancellationToken);
        if (existing is not null)
        {
            // A changed message is not news worth a second notification.
            var updated = existing.Update(contact.Value, command.Message, now);
            if (updated.IsFailure) return updated;
        }
        else
        {
            var shown = GearInterest.Show(listing, command.Viewer.MemberId, contact.Value, command.Message, now);
            if (shown.IsFailure) return shown.Error;
            interests.Add(shown.Value);
            outbox.Enqueue(new GearInterestShown(listing.Id, listing.OwnerId, listing.Title, shown.Value.MemberName, shown.Value.Message));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record WithdrawInterestCommand(Guid ListingId, Viewer Viewer) : ICommand;

internal sealed class WithdrawInterestHandler(IGearInterestRepository interests, IUnitOfWork unitOfWork) : ICommandHandler<WithdrawInterestCommand>
{
    public async Task<Result> HandleAsync(WithdrawInterestCommand command, CancellationToken cancellationToken)
    {
        var interest = await interests.FindAsync(command.ListingId, command.Viewer.MemberId, cancellationToken);
        if (interest is null) return Result.Success();
        interests.Remove(interest); // the owner no longer sees the rider's number
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
