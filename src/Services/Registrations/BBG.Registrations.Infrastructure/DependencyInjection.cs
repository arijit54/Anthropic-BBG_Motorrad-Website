using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Http;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Infrastructure.Clients;
using BBG.Registrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Registrations.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRegistrationsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<RegistrationsDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("RegistrationsDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "registrations")));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<RegistrationsDbContext>());
        services.AddScoped<IRegistrationRepository, RegistrationRepository>();
        services.AddScoped<IRegistrationReadModel, RegistrationReadModel>();
        services.AddEfCoreOutbox<RegistrationsDbContext>(configuration);

        services.AddInternalServiceClient<IRideCatalog, RidesRestClient>(configuration, "Rides");
        services.AddInternalServiceClient<IMemberDirectory, MembersRestClient>(configuration, "Members");
        return services;
    }
}
