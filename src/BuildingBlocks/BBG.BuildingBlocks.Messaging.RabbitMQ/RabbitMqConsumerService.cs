using System.Text;
using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

/// <summary>
/// Consumes this service's queue and dispatches each message to its handler inside a fresh DI scope.
/// Failed messages are retried in-process (each attempt gets a new scope, e.g. a fresh DbContext,
/// which resolves optimistic-concurrency conflicts) and then dead-lettered.
/// </summary>
internal sealed class RabbitMqConsumerService(
    IRabbitMqConnection connection,
    EventSubscriptionRegistry registry,
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqConsumerService> logger) : BackgroundService
{
    private IModel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.QueueName))
        {
            throw new InvalidOperationException("RabbitMq:QueueName must be configured for a service that consumes events.");
        }

        _channel = await ConnectWithRetryAsync(stoppingToken);
        if (_channel is null) return;

        RabbitMqTopology.DeclareServiceQueue(_channel, o, registry.EventNames);
        _channel.BasicQos(0, o.PrefetchCount, global: false);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.Received += (_, delivery) => OnMessageAsync(delivery, stoppingToken);
        _channel.BasicConsume(o.QueueName, autoAck: false, consumer);

        logger.LogInformation("Consuming {Queue} for events: {Events}", o.QueueName, string.Join(", ", registry.EventNames));
        await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
    }

    private async Task OnMessageAsync(BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        var channel = _channel!;
        var eventName = delivery.BasicProperties.Type ?? delivery.RoutingKey;

        if (!registry.TryGet(eventName, out var dispatch))
        {
            logger.LogWarning("No handler for {Event}; dead-lettering message {MessageId}", eventName, delivery.BasicProperties.MessageId);
            channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        var payload = Encoding.UTF8.GetString(delivery.Body.Span);
        var maxAttempts = Math.Max(1, options.Value.MaxDeliveryAttempts);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await dispatch(scope.ServiceProvider, payload, stoppingToken);
                channel.BasicAck(delivery.DeliveryTag, multiple: false);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Attempt {Attempt}/{Max} failed for {Event}; retrying", attempt, maxAttempts, eventName);
                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Handling {Event} failed permanently; dead-lettering message {MessageId}", eventName, delivery.BasicProperties.MessageId);
                channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: false);
                return;
            }
        }
    }

    private async Task<IModel?> ConnectWithRetryAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                return connection.CreateChannel();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "RabbitMQ not reachable; retrying in {Delay}", delay);
                await Task.Delay(delay, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
            }
        }

        return null;
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        base.Dispose();
    }
}
