using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Community.Application.Abstractions;
using BBG.Community.Application.UseCases;
using BBG.Community.Domain;

namespace BBG.Community.Api.Endpoints;

internal sealed class StoryEndpoints : IEndpointModule
{
    public sealed record StoryRequest(StoryKind Kind, string Title, string? Summary, string Body, Guid? CoverPhotoId);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var stories = app.MapGroup("/api/community/stories").WithTags("Stories");

        stories.MapGet("/", async (StoryKind? kind, int? take, IQueryHandler<ListStoriesQuery, IReadOnlyList<StorySummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListStoriesQuery(kind, take ?? 20), ct)).ToHttpResult(s => Results.Ok(s)))
            .AllowAnonymous();

        stories.MapGet("/{storyId:guid}", async (Guid storyId, IQueryHandler<GetStoryQuery, StoryDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetStoryQuery(storyId), ct)).ToHttpResult(s => Results.Ok(s)))
            .AllowAnonymous();

        stories.MapPost("/", async (StoryRequest body, ClaimsPrincipal user, ICommandHandler<PublishStoryCommand, Guid> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new PublishStoryCommand(Draft(body), user.ToViewer()), ct))
                    .ToHttpResult(id => Results.Created($"/api/community/stories/{id}", new { id })))
            .RequireAuthorization(Policies.Admin);

        stories.MapPut("/{storyId:guid}", async (Guid storyId, StoryRequest body, ICommandHandler<EditStoryCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new EditStoryCommand(storyId, Draft(body)), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        stories.MapDelete("/{storyId:guid}", async (Guid storyId, ICommandHandler<DeleteStoryCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new DeleteStoryCommand(storyId), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);
    }

    private static StoryDraft Draft(StoryRequest body) => new(body.Kind, body.Title ?? string.Empty, body.Summary, body.Body ?? string.Empty, body.CoverPhotoId);
}
