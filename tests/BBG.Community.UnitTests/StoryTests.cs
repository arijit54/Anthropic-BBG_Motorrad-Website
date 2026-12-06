using BBG.Community.Application.Abstractions;
using BBG.Community.Application.UseCases;
using BBG.Community.Domain;
using BBG.Testing;

namespace BBG.Community.UnitTests;

public class StoryTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 12, 1);

    private static StoryDraft Draft(string body = "We left Kolkata at four.\n\nBy noon the hills were ours.", string? summary = null, Guid? cover = null) =>
        new(StoryKind.RideStory, "Five days in West Sikkim", summary, body, cover);

    [Fact]
    public void A_story_without_a_summary_gets_one_from_its_first_words()
    {
        var story = Story.Publish(Draft(), Guid.NewGuid(), "Captain Arjun", Clock.Now).Value;
        Assert.Equal("We left Kolkata at four. By noon the hills were ours.", story.Summary);
        Assert.Equal(1, story.ReadMinutes);
    }

    [Fact]
    public void Long_bodies_are_summarised_at_a_word_boundary()
    {
        var body = string.Join(' ', Enumerable.Repeat("throttle", 600));
        var story = Story.Publish(Draft(body), Guid.NewGuid(), "Captain Arjun", Clock.Now).Value;
        Assert.EndsWith("throttle…", story.Summary);
        Assert.True(story.Summary.Length <= 181);
        Assert.Equal(3, story.ReadMinutes);
    }

    [Fact]
    public void A_story_needs_a_title_and_a_body()
    {
        Assert.Equal(CommunityErrors.InvalidStoryTitle, Story.Publish(Draft() with { Title = "Hi" }, Guid.NewGuid(), "A", Clock.Now).Error);
        Assert.Equal(CommunityErrors.InvalidStoryBody, Story.Publish(Draft(body: "  "), Guid.NewGuid(), "A", Clock.Now).Error);
        Assert.Equal(CommunityErrors.InvalidStoryKind, Story.Publish(Draft() with { Kind = (StoryKind)42 }, Guid.NewGuid(), "A", Clock.Now).Error);
    }

    [Fact]
    public async Task A_cover_must_be_a_published_gallery_photo()
    {
        var read = new FakeReadModel();
        var handler = new PublishStoryHandler(new InMemoryStories(), read, new CountingUnitOfWork(), Clock);
        var author = new Viewer(Guid.NewGuid(), "Captain Arjun", true);

        Assert.Equal(CommunityErrors.CoverNotFound, (await handler.HandleAsync(new PublishStoryCommand(Draft(cover: Guid.NewGuid()), author), CancellationToken.None)).Error);

        var published = Guid.NewGuid();
        read.Published.Add(published);
        Assert.True((await handler.HandleAsync(new PublishStoryCommand(Draft(cover: published), author), CancellationToken.None)).IsSuccess);
    }

    private sealed class InMemoryStories : IStoryRepository
    {
        public List<Story> Items { get; } = [];
        public Task<Story?> GetAsync(Guid storyId, CancellationToken cancellationToken) => Task.FromResult(Items.SingleOrDefault(s => s.Id == storyId));
        public void Add(Story story) => Items.Add(story);
        public void Remove(Story story) => Items.Remove(story);
    }

    private sealed class FakeReadModel : ICommunityReadModel
    {
        public HashSet<Guid> Published { get; } = [];
        public Task<bool> IsPublishedAsync(Guid photoId, CancellationToken cancellationToken) => Task.FromResult(Published.Contains(photoId));
        public Task<IReadOnlyList<PhotoDto>> ListPhotosAsync(PhotoStatus status, Guid? uploadedBy, DateTimeOffset? before, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ImageDto?> GetImageAsync(Guid photoId, ImageVariant variant, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StorySummaryDto>> ListStoriesAsync(StoryKind? kind, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StoryDto?> GetStoryAsync(Guid storyId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
