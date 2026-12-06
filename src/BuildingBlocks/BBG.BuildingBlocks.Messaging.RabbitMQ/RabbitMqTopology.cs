using RabbitMQ.Client;

namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

internal static class RabbitMqTopology
{
    public static string DeadLetterExchange(RabbitMqOptions o) => $"{o.Exchange}.dlx";
    public static string DeadLetterQueue(RabbitMqOptions o) => $"{o.QueueName}.dlq";

    public static void DeclareExchange(IModel channel, RabbitMqOptions o) =>
        channel.ExchangeDeclare(o.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);

    public static void DeclareServiceQueue(IModel channel, RabbitMqOptions o, IEnumerable<string> routingKeys)
    {
        DeclareExchange(channel, o);

        var dlx = DeadLetterExchange(o);
        channel.ExchangeDeclare(dlx, ExchangeType.Direct, durable: true, autoDelete: false);
        channel.QueueDeclare(DeadLetterQueue(o), durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind(DeadLetterQueue(o), dlx, routingKey: o.QueueName);

        channel.QueueDeclare(o.QueueName, durable: true, exclusive: false, autoDelete: false, arguments: new Dictionary<string, object>
        {
            ["x-dead-letter-exchange"] = dlx,
            ["x-dead-letter-routing-key"] = o.QueueName
        });

        foreach (var key in routingKeys)
        {
            channel.QueueBind(o.QueueName, o.Exchange, key);
        }
    }
}
