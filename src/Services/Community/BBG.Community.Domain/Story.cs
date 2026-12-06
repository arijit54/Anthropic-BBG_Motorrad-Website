using BBG.BuildingBlocks.Common.Results;

namespace BBG.Community.Domain;

/// <summary>What a story is about, which readers filter by.</summary>
public enum StoryKind
{
    /// <summary>A ride report or a rider's story from the road.</summary>
    RideStory,
    RoadSafety,
    Wellness,
    ClubNews
}

/// <summary>A piece written by the captains for the brotherhood: ride reports, safety notes, wellbeing.</summary>
public sealed class Story
{
    public const int MaxTitleLength = 120;
    public const int MaxSummaryLength = 300;
    public const int MaxBodyLength = 12000;

    private Story() { } // EF Core

    public Guid Id { get; private set; }
    public StoryKind Kind { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Summary { get; private set; } = string.Empty;

    /// <summary>Plain text; a blank line starts a new paragraph.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>A gallery photo shown at the top; null shows the club's artwork.</summary>
    public Guid? CoverPhotoId { get; private set; }
    public Guid AuthorId { get; private set; }
    public string AuthorName { get; private set; } = string.Empty;
    /// <summary>About 200 words a minute, never less than one.</summary>
    public int ReadMinutes { get; private set; }

    public DateTimeOffset PublishedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Story> Publish(StoryDraft draft, Guid authorId, string authorName, DateTimeOffset now)
    {
        var validation = Validate(draft);
        if (validation.IsFailure) return validation.Error;

        var story = new Story
        {
            Id = Guid.NewGuid(),
            AuthorId = authorId,
            AuthorName = string.IsNullOrWhiteSpace(authorName) ? "BBG captains" : authorName.Trim(),
            PublishedAt = now
        };
        story.Apply(draft, now);
        return story;
    }

    public Result Edit(StoryDraft draft, DateTimeOffset now)
    {
        var validation = Validate(draft);
        if (validation.IsFailure) return validation;
        Apply(draft, now);
        return Result.Success();
    }

    private static Result Validate(StoryDraft draft)
    {
        if (!Enum.IsDefined(draft.Kind)) return CommunityErrors.InvalidStoryKind;
        if (draft.Title?.Trim() is not { Length: >= 3 and <= MaxTitleLength }) return CommunityErrors.InvalidStoryTitle;
        if (draft.Summary?.Trim() is { Length: > MaxSummaryLength }) return CommunityErrors.InvalidStorySummary;
        if (draft.Body?.Trim() is not { Length: >= 1 and <= MaxBodyLength }) return CommunityErrors.InvalidStoryBody;
        return Result.Success();
    }

    private void Apply(StoryDraft draft, DateTimeOffset now)
    {
        Kind = draft.Kind;
        Title = draft.Title.Trim();
        Body = draft.Body.Replace("\r\n", "\n").Trim();
        Summary = string.IsNullOrWhiteSpace(draft.Summary) ? Excerpt(Body) : draft.Summary.Trim();
        CoverPhotoId = draft.CoverPhotoId;
        ReadMinutes = Math.Max(1, (int)Math.Round(Body.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length / 200.0));
        UpdatedAt = now;
    }

    /// <summary>The first sentences of the body, cut at a word, for cards that have no summary.</summary>
    private static string Excerpt(string body)
    {
        var flat = string.Join(' ', body.Split((char[])['\n', ' '], StringSplitOptions.RemoveEmptyEntries));
        if (flat.Length <= 180) return flat;
        var cut = flat.LastIndexOf(' ', 180);
        return flat[..(cut > 100 ? cut : 180)] + "…";
    }
}

public sealed record StoryDraft(StoryKind Kind, string Title, string? Summary, string Body, Guid? CoverPhotoId);
