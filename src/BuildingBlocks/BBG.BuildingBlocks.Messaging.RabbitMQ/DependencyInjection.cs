using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

public static class DependencyInjection
{
    public static MessagingBuilder AddRabbitMqMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.TryAddSingleton<IRabbitMqConnection, RabbitMqConnection>();
        services.TryAddSingleton<IMessagePublisher, RabbitMqMessagePublisher>();
        return new MessagingBuilder(services, s => s.AddHostedService<RabbitMqConsumerService>());
    }
}
