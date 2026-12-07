using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

public static class MemberErrors
{
    public static readonly Error NotFound = Error.NotFound("members.not_found", "Member profile not found.");
    public static readonly Error AlreadyExists = Error.Conflict("members.already_exists", "A profile already exists for this account.");
    public static readonly Error InvalidName = Error.Validation("members.invalid_name", "Full name must be 2-120 characters.");
    public static readonly Error InvalidPhone = Error.Validation("members.invalid_phone", "Phone number must be 7-20 characters of digits, spaces, '+' or '-'.");
    public static readonly Error InvalidCity = Error.Validation("members.invalid_city", "City must be at most 80 characters.");
    public static readonly Error InvalidMotorcycle = Error.Validation("members.invalid_motorcycle", "Make and model are required (max 60 characters each).");
    public static readonly Error InvalidModelYear = Error.Validation("members.invalid_model_year", "Model year is out of range.");
    public static readonly Error MotorcycleLimit = Error.Validation("members.motorcycle_limit", $"A member can register at most {Member.MaxMotorcycles} motorcycles.");
    public static readonly Error InvalidNickname = Error.Validation("members.invalid_nickname", $"A bike's nickname can be at most {Motorcycle.MaxNicknameLength} characters.");
    public static readonly Error InvalidBikeStory = Error.Validation("members.invalid_bike_story", $"A bike's story can be at most {Motorcycle.MaxStoryLength} characters.");
    public static readonly Error InvalidHandle = Error.Validation("members.invalid_handle",
        $"A handle is {Member.MinHandleLength}-{Member.MaxHandleLength} lower-case letters, digits and hyphens, like asha-rao.");
    public static readonly Error HandleRequired = Error.Validation("members.handle_required", "Choose a handle: it is your public profile's address.");
    public static readonly Error HandleTaken = Error.Conflict("members.handle_taken", "Another rider already has that handle.");
    public static readonly Error InvalidBio = Error.Validation("members.invalid_bio", $"Your bio can be at most {Member.MaxBioLength} characters.");
    public static readonly Error InvalidRidingSince = Error.Validation("members.invalid_riding_since", "The year you started riding is out of range.");
    public static readonly Error RiderNotFound = Error.NotFound("members.rider_not_found", "No rider shows a public profile under that handle.");
    public static readonly Error PhotoNotFound = Error.NotFound("members.photo_not_found", "Photo not found.");
    public static readonly Error ImageMissing = Error.Validation("members.image_missing", "Choose a photo to upload.");
    public static readonly Error UnsupportedImage = Error.Validation("members.unsupported_image", "Photos must be JPEG, PNG or WebP.");
    public static readonly Error InvalidImageSize = Error.Validation("members.invalid_image_size", "The photo's size is out of range.");
    public static Error ImageTooLarge(int maxBytes) => Error.Validation("members.image_too_large", $"The photo must be at most {maxBytes / 1024} KB.");
    public static readonly Error MotorcycleNotFound = Error.NotFound("members.motorcycle_not_found", "Motorcycle not found in your garage.");
}
