using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

public static class DependencyInjection
{
    public static RabbitMqMessagingBuilder AddRabbitMqMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.TryAddSingleton<IRabbitMqConnection, RabbitMqConnection>();
        services.TryAddSingleton<IMessagePublisher, RabbitMqMessagePublisher>();
        return new RabbitMqMessagingBuilder(services);
    }
}

public sealed class RabbitMqMessagingBuilder
{
    private readonly IServiceCollection _services;
    private readonly EventSubscriptionRegistry _registry = new();
    private bool _consumerRegistered;

    internal RabbitMqMessagingBuilder(IServiceCollection services) => _services = services;

    /// <summary>Subscribes this service to <typeparamref name="TEvent"/> and routes it to <typeparamref name="THandler"/>.</summary>
    public RabbitMqMessagingBuilder Subscribe<TEvent, THandler>()
        where TEvent : IntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        _services.AddScoped<IIntegrationEventHandler<TEvent>, THandler>();
        _registry.Add(IntegrationEvent.NameOf<TEvent>(), static (sp, payload, ct) =>
            sp.GetRequiredService<IIntegrationEventHandler<TEvent>>()
              .HandleAsync(IntegrationEventSerializer.Deserialize<TEvent>(payload), ct));

        if (!_consumerRegistered)
        {
            _services.AddSingleton(_registry);
            _services.AddHostedService<RabbitMqConsumerService>();
            _consumerRegistered = true;
        }

        return this;
    }
}
