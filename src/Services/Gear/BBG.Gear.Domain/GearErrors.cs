using BBG.BuildingBlocks.Common.Results;

namespace BBG.Gear.Domain;

public static class GearErrors
{
    public static readonly Error ListingNotFound = Error.NotFound("gear.listing_not_found", "That gear listing isn't available.");
    public static readonly Error PhotoNotFound = Error.NotFound("gear.photo_not_found", "Photo not found.");
    public static readonly Error InvalidTitle = Error.Validation("gear.invalid_title", $"Give the item a name of 3-{GearListing.MaxTitleLength} characters.");
    public static readonly Error InvalidDescription = Error.Validation("gear.invalid_description", $"The description can be at most {GearListing.MaxDescriptionLength} characters.");
    public static readonly Error InvalidCategory = Error.Validation("gear.invalid_category", "Choose what kind of gear it is.");
    public static readonly Error InvalidCondition = Error.Validation("gear.invalid_condition", "Choose the item's condition.");
    public static readonly Error InvalidSize = Error.Validation("gear.invalid_size", $"The size can be at most {GearListing.MaxSizeLength} characters.");
    public static readonly Error InvalidCity = Error.Validation("gear.invalid_city", $"The place can be at most {GearListing.MaxCityLength} characters.");
    public static readonly Error NoPrice = Error.Validation("gear.no_price", "Offer it for rent, for sale, or both, with a price.");
    public static readonly Error InvalidPrice = Error.Validation("gear.invalid_price", $"Prices are whole rupees, from ₹1 to ₹{GearListing.MaxPrice:N0}.");
    public static readonly Error InvalidDeposit = Error.Validation("gear.invalid_deposit", $"The deposit is whole rupees, at most ₹{GearListing.MaxPrice:N0}, and only for rentals.");
    public static readonly Error NotYourListing = Error.Forbidden("gear.not_your_listing", "Only the rider who listed this gear, or a captain, can do that.");
    public static readonly Error Closed = Error.Conflict("gear.closed", "This listing is closed.");
    public static readonly Error TooManyPhotos = Error.Conflict("gear.too_many_photos", $"A listing can have at most {GearListing.MaxPhotos} photos.");
    public static readonly Error NotPending = Error.Conflict("gear.not_pending", "This listing isn't waiting for review.");
    public static readonly Error InvalidRejectionReason = Error.Validation("gear.invalid_reason", $"Tell the rider why, in at most {GearListing.MaxReasonLength} characters.");
    public static readonly Error NotOpenForInterest = Error.Conflict("gear.not_open", "This gear isn't open for interest right now.");
    public static readonly Error OwnListing = Error.Validation("gear.own_listing", "That's your own listing.");
    public static readonly Error InvalidMessage = Error.Validation("gear.invalid_message", $"Keep the message to {GearInterest.MaxMessageLength} characters.");
    public static readonly Error ProfileRequired = Error.Validation("gear.profile_required", "Complete your rider profile (with a phone number) first, so the owner can reach you.");
    public static Error DependencyUnavailable(string service) => Error.Unavailable("gear.dependency_unavailable", $"The {service} service is unavailable right now. Try again in a moment.");

    // Photos (same rules as the gallery)
    public static readonly Error InvalidImageSize = Error.Validation("gear.invalid_image_size", $"A photo can be at most {GearPhoto.MaxLargeEdge} px on each side.");
    public static readonly Error ImageMissing = Error.Validation("gear.image_missing", "Choose a photo.");
    public static readonly Error UnsupportedImage = Error.Validation("gear.unsupported_image", "Photos must be JPEG, WebP or PNG.");
    public static Error ImageTooLarge(int maxBytes) =>
        Error.Validation("gear.image_too_large", $"That photo is too large once prepared (at most {maxBytes / 1024} KB).");
}
