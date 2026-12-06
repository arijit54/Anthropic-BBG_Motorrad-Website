using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Community.Application.Abstractions;
using BBG.Community.Domain;

namespace BBG.Community.Application.UseCases;

public sealed record PublishStoryCommand(StoryDraft Draft, Viewer Author) : ICommand<Guid>;

internal sealed class PublishStoryHandler(IStoryRepository stories, ICommunityReadModel read, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<PublishStoryCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(PublishStoryCommand command, CancellationToken cancellationToken)
    {
        if (!await StoryCover.IsUsableAsync(command.Draft.CoverPhotoId, read, cancellationToken)) return CommunityErrors.CoverNotFound;

        var story = Story.Publish(command.Draft, command.Author.MemberId, command.Author.Name, clock.GetUtcNow());
        if (story.IsFailure) return story.Error;

        stories.Add(story.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return story.Value.Id;
    }
}

public sealed record EditStoryCommand(Guid StoryId, StoryDraft Draft) : ICommand;

internal sealed class EditStoryHandler(IStoryRepository stories, ICommunityReadModel read, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<EditStoryCommand>
{
    public async Task<Result> HandleAsync(EditStoryCommand command, CancellationToken cancellationToken)
    {
        var story = await stories.GetAsync(command.StoryId, cancellationToken);
        if (story is null) return CommunityErrors.StoryNotFound;
        if (command.Draft.CoverPhotoId != story.CoverPhotoId &&
            !await StoryCover.IsUsableAsync(command.Draft.CoverPhotoId, read, cancellationToken)) return CommunityErrors.CoverNotFound;

        var edited = story.Edit(command.Draft, clock.GetUtcNow());
        if (edited.IsFailure) return edited;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record DeleteStoryCommand(Guid StoryId) : ICommand;

internal sealed class DeleteStoryHandler(IStoryRepository stories, IUnitOfWork unitOfWork) : ICommandHandler<DeleteStoryCommand>
{
    public async Task<Result> HandleAsync(DeleteStoryCommand command, CancellationToken cancellationToken)
    {
        var story = await stories.GetAsync(command.StoryId, cancellationToken);
        if (story is null) return Result.Success();
        stories.Remove(story);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record ListStoriesQuery(StoryKind? Kind, int Take) : IQuery<IReadOnlyList<StorySummaryDto>>;

public sealed record GetStoryQuery(Guid StoryId) : IQuery<StoryDto>;

internal sealed class StoryQueries(ICommunityReadModel read) :
    IQueryHandler<ListStoriesQuery, IReadOnlyList<StorySummaryDto>>,
    IQueryHandler<GetStoryQuery, StoryDto>
{
    public async Task<Result<IReadOnlyList<StorySummaryDto>>> HandleAsync(ListStoriesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<StorySummaryDto>>.Success(await read.ListStoriesAsync(query.Kind, Math.Clamp(query.Take, 1, 50), cancellationToken));

    public async Task<Result<StoryDto>> HandleAsync(GetStoryQuery query, CancellationToken cancellationToken) =>
        await read.GetStoryAsync(query.StoryId, cancellationToken) is { } story ? story : CommunityErrors.StoryNotFound;
}

internal static class StoryCover
{
    /// <summary>No cover, or a photo the public can already see.</summary>
    public static async Task<bool> IsUsableAsync(Guid? photoId, ICommunityReadModel read, CancellationToken cancellationToken) =>
        photoId is not { } id || await read.IsPublishedAsync(id, cancellationToken);
}
