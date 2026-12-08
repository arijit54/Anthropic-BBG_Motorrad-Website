using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Community.Application.Abstractions;
using BBG.Community.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Community.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddCommunityApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<EraseMemberDataCommand>, EraseMemberDataHandler>();
        services.AddScoped<ICommandHandler<SharePhotoCommand, PhotoDto>, SharePhotoHandler>();
        services.AddScoped<ICommandHandler<PublishPhotoCommand>, PublishPhotoHandler>();
        services.AddScoped<ICommandHandler<RemovePhotoCommand>, RemovePhotoHandler>();
        services.AddScoped<IQueryHandler<ListPhotosQuery, IReadOnlyList<PhotoDto>>, PhotoQueries>();
        services.AddScoped<IQueryHandler<ListPendingPhotosQuery, IReadOnlyList<PhotoDto>>, PhotoQueries>();
        services.AddScoped<IQueryHandler<ListMyPhotosQuery, IReadOnlyList<PhotoDto>>, PhotoQueries>();
        services.AddScoped<IQueryHandler<GetPhotoImageQuery, ImageDto>, GetPhotoImageHandler>();

        services.AddScoped<ICommandHandler<PublishStoryCommand, Guid>, PublishStoryHandler>();
        services.AddScoped<ICommandHandler<EditStoryCommand>, EditStoryHandler>();
        services.AddScoped<ICommandHandler<DeleteStoryCommand>, DeleteStoryHandler>();
        services.AddScoped<IQueryHandler<ListStoriesQuery, IReadOnlyList<StorySummaryDto>>, StoryQueries>();
        services.AddScoped<IQueryHandler<GetStoryQuery, StoryDto>, StoryQueries>();
        return services;
    }
}
