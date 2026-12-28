using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.BuildingBlocks.Messaging.AzureServiceBus;
using BBG.BuildingBlocks.Messaging.RabbitMQ;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.BuildingBlocks.Messaging.Hosting;

public static class DependencyInjection
{
    /// <summary>
    /// The broker for this deployment: Azure Service Bus when <c>ServiceBus:FullyQualifiedNamespace</c> (or
    /// <c>ServiceBus:ConnectionString</c>) is set, as on Azure; otherwise RabbitMQ, as in docker compose and on a server.
    /// </summary>
    public static MessagingBuilder AddMessaging(this IServiceCollection services, IConfiguration configuration) =>
        configuration.IsAzureServiceBusConfigured()
            ? services.AddAzureServiceBusMessaging(configuration)
            : services.AddRabbitMqMessaging(configuration);
}
