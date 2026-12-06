using BBG.BuildingBlocks.Common.Results;

namespace BBG.Community.Domain;

public static class CommunityErrors
{
    public static readonly Error PhotoNotFound = Error.NotFound("community.photo_not_found", "Photo not found.");
    public static readonly Error StoryNotFound = Error.NotFound("community.story_not_found", "Story not found.");
    public static readonly Error InvalidCaption = Error.Validation("community.invalid_caption", $"Give the photo a caption of at most {Photo.MaxCaptionLength} characters.");
    public static readonly Error InvalidPlace = Error.Validation("community.invalid_place", $"The place can be at most {Photo.MaxPlaceLength} characters.");
    public static readonly Error InvalidImageSize = Error.Validation("community.invalid_image_size", $"A photo can be at most {Photo.MaxLargeEdge} px on each side.");
    public static readonly Error ImageMissing = Error.Validation("community.image_missing", "Choose a photo to share.");
    public static readonly Error UnsupportedImage = Error.Validation("community.unsupported_image", "Photos must be JPEG, WebP or PNG.");
    public static Error ImageTooLarge(int maxBytes) =>
        Error.Validation("community.image_too_large", $"That photo is too large once prepared (at most {maxBytes / 1024} KB).");
    public static readonly Error NotYourPhoto = Error.Forbidden("community.not_your_photo", "Only the rider who shared a photo, or a captain, can remove it.");
    public static readonly Error InvalidStoryKind = Error.Validation("community.invalid_story_kind", "Choose what the story is about.");
    public static readonly Error InvalidStoryTitle = Error.Validation("community.invalid_story_title", $"A story needs a title of 3-{Story.MaxTitleLength} characters.");
    public static readonly Error InvalidStorySummary = Error.Validation("community.invalid_story_summary", $"The summary can be at most {Story.MaxSummaryLength} characters.");
    public static readonly Error InvalidStoryBody = Error.Validation("community.invalid_story_body", $"Write the story (at most {Story.MaxBodyLength} characters).");
    public static readonly Error CoverNotFound = Error.Validation("community.cover_not_found", "The cover photo must be a published gallery photo.");
}
