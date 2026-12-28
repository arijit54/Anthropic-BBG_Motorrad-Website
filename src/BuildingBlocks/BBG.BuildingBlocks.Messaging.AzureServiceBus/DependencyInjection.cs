using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

public static class DependencyInjection
{
    public static MessagingBuilder AddAzureServiceBusMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ServiceBusOptions>(configuration.GetSection(ServiceBusOptions.SectionName));
        services.TryAddSingleton<ServiceBusConnection>();
        services.TryAddSingleton<IMessagePublisher, ServiceBusMessagePublisher>();
        return new MessagingBuilder(services, s => s.AddHostedService<ServiceBusConsumerService>());
    }

    public static bool IsAzureServiceBusConfigured(this IConfiguration configuration) =>
        configuration.GetSection(ServiceBusOptions.SectionName).Get<ServiceBusOptions>()?.IsConfigured == true;
}
