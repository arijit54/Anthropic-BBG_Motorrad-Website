namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";

    /// <summary>Topic exchange shared by all services. Routing key = event name.</summary>
    public string Exchange { get; set; } = "bbg.events";

    /// <summary>Queue owned by THIS service. Each service has exactly one queue (competing consumers when scaled out).</summary>
    public string QueueName { get; set; } = string.Empty;

    public ushort PrefetchCount { get; set; } = 10;

    /// <summary>In-process attempts before a message is dead-lettered.</summary>
    public int MaxDeliveryAttempts { get; set; } = 3;
}
