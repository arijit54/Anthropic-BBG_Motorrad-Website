using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Members.Application.Abstractions;
using BBG.Members.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Members.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMembersInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<MembersDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("MembersDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "members")));
        services.AddScoped<IMemberDataEraser, MemberDataEraser>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<MembersDbContext>());
        services.AddScoped<IMemberRepository, MemberRepository>();
        services.AddScoped<IMotorcyclePhotoStore, MotorcyclePhotoStore>();
        services.AddScoped<IBikeLogRepository, BikeLogRepository>();
        services.AddScoped<IRideLogRepository, RideLogRepository>();
        services.AddScoped<IMemberReadModel, MemberReadModel>();
        return services;
    }
}
