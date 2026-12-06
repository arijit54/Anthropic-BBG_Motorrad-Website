using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Rides.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRidesInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<RidesDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("RidesDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "rides")));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<RidesDbContext>());
        services.AddScoped<IRideRepository, RideRepository>();
        services.AddScoped<IRideReadModel, RideReadModel>();
        services.AddEfCoreOutbox<RidesDbContext>(configuration);
        return services;
    }
}
