using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Http;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Infrastructure.Clients;
using BBG.Gear.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Gear.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddGearInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<GearDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("GearDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "gear")));
        services.AddScoped<IMemberDataEraser, MemberDataEraser>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<GearDbContext>());
        services.AddScoped<IGearListingRepository, GearListingRepository>();
        services.AddScoped<IGearInterestRepository, GearInterestRepository>();
        services.AddScoped<IGearReadModel, GearReadModel>();
        services.AddEfCoreOutbox<GearDbContext>(configuration);
        services.AddInternalServiceClient<IMemberDirectory, MembersRestClient>(configuration, "Members");
        return services;
    }
}
