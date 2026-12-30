using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;

public static class DependencyInjection
{
    public static IServiceCollection AddEfCoreOutbox<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<OutboxSignal>();
        services.AddScoped<IIntegrationEventOutbox, EfCoreOutbox<TContext>>();
        services.AddHostedService<OutboxDispatcher<TContext>>();
        return services;
    }
}
