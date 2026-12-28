using Azure.Messaging.ServiceBus;
using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

internal sealed class ServiceBusMessagePublisher(ServiceBusConnection connection, IOptions<ServiceBusOptions> options) : IMessagePublisher
{
    private readonly Lazy<ServiceBusSender> _sender = new(() => connection.Client.CreateSender(options.Value.TopicName));

    public Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken) =>
        _sender.Value.SendMessageAsync(ToServiceBusMessage(message), cancellationToken);

    internal static ServiceBusMessage ToServiceBusMessage(OutgoingMessage message) => new(BinaryData.FromString(message.Payload))
    {
        MessageId = message.MessageId.ToString(),   // with duplicate detection on, a re-sent outbox message is dropped
        Subject = message.EventName,                // subscriptions filter on this
        ContentType = "application/json",
    };
}
