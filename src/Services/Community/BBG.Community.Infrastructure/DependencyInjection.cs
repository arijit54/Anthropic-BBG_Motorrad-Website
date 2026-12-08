using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Community.Application.Abstractions;
using BBG.Community.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Community.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCommunityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<CommunityDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("CommunityDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "community")));
        services.AddScoped<IMemberDataEraser, MemberDataEraser>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<CommunityDbContext>());
        services.AddScoped<IPhotoRepository, PhotoRepository>();
        services.AddScoped<IStoryRepository, StoryRepository>();
        services.AddScoped<ICommunityReadModel, CommunityReadModel>();
        return services;
    }
}
