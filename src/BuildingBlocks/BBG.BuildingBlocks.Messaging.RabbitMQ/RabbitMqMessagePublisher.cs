using System.Text;
using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

internal sealed class RabbitMqMessagePublisher(IRabbitMqConnection connection, IOptions<RabbitMqOptions> options) : IMessagePublisher
{
    private static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(5);

    public Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        var o = options.Value;
        using var channel = connection.CreateChannel();
        RabbitMqTopology.DeclareExchange(channel, o);
        channel.ConfirmSelect();

        var props = channel.CreateBasicProperties();
        props.Persistent = true;
        props.MessageId = message.MessageId.ToString();
        props.Type = message.EventName;
        props.ContentType = "application/json";

        channel.BasicPublish(o.Exchange, routingKey: message.EventName, mandatory: false, props, Encoding.UTF8.GetBytes(message.Payload));
        channel.WaitForConfirmsOrDie(ConfirmTimeout);
        return Task.CompletedTask;
    }
}
