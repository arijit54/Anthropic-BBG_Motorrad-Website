using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Http;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Infrastructure.Clients;
using BBG.Tracking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.Tracking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTrackingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<TrackingDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("TrackingDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "tracking")));
        services.AddScoped<IMemberDataEraser, MemberDataEraser>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<TrackingDbContext>());
        services.AddScoped<IRideSessionRepository, RideSessionRepository>();
        services.AddScoped<IRiderPositionRepository, RiderPositionRepository>();
        services.AddScoped<ISosAlertRepository, SosAlertRepository>();
        services.AddScoped<IRiderOutRepository, RiderOutRepository>();
        services.AddEfCoreOutbox<TrackingDbContext>(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.Configure<RosterCacheOptions>(configuration.GetSection(RosterCacheOptions.SectionName));
        services.AddSingleton<RosterCache>();
        services.AddInternalServiceClient<IRidesClient, RidesRestClient>(configuration, "Rides");
        services.AddInternalServiceClient<IRegistrationsClient, RegistrationsRestClient>(configuration, "Registrations");
        services.AddScoped<IRideRosterProvider, RideRosterProvider>();
        services.Configure<OverdueOptions>(configuration.GetSection(OverdueOptions.SectionName));
        services.AddHostedService<OverdueWatch>();
        services.AddHostedService<ForgetSilentRiders>();
        return services;
    }
}
