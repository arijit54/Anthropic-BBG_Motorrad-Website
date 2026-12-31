using Microsoft.Extensions.DependencyInjection.Extensions;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Infrastructure.Maps;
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
        services.AddScoped<IRidePosterStore, RidePosterStore>();
        services.AddEfCoreOutbox<RidesDbContext>(configuration);

        services.AddMemoryCache();
        services.AddOptions<MapsOptions>().Bind(configuration.GetSection(MapsOptions.SectionName));
        foreach (var name in new[] { OsrmRoadRouter.HttpClientName, ValhallaRoadRouter.HttpClientName, NominatimPlaceDirectory.HttpClientName, PhotonPlaceDirectory.HttpClientName, GoogleMapLinkResolver.HttpClientName, TerrainRoadHeights.HttpClientName })
        {
            var builder = services.AddHttpClient(name, (sp, http) =>
            {
                var maps = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MapsOptions>>().Value;
                http.Timeout = maps.RequestTimeout;
                http.DefaultRequestHeaders.UserAgent.ParseAdd(maps.UserAgent);
            });
            // Short map links are followed one checked hop at a time (Google's hosts only), never automatically.
            if (name == GoogleMapLinkResolver.HttpClientName)
                builder.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        }
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<OsrmRoadRouter>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(OsrmRoadRouter.HttpClientName)));
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<ValhallaRoadRouter>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(ValhallaRoadRouter.HttpClientName)));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IRoadRouter, FallbackRoadRouter>();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<NominatimPlaceDirectory>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(NominatimPlaceDirectory.HttpClientName)));
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<PhotonPlaceDirectory>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(PhotonPlaceDirectory.HttpClientName)));
        services.AddScoped<IPlaceDirectory, CombinedPlaceDirectory>();
        services.AddScoped<IRoadHeights>(sp => ActivatorUtilities.CreateInstance<TerrainRoadHeights>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(TerrainRoadHeights.HttpClientName)));
        services.AddScoped<IMapLinkResolver>(sp => ActivatorUtilities.CreateInstance<GoogleMapLinkResolver>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(GoogleMapLinkResolver.HttpClientName)));
        return services;
    }
}
