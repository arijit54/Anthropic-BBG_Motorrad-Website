using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace BBG.BuildingBlocks.Messaging.RabbitMQ;

public interface IRabbitMqConnection
{
    IModel CreateChannel();
}

/// <summary>One long-lived, auto-recovering connection per process; channels are cheap and created per use.</summary>
internal sealed class RabbitMqConnection : IRabbitMqConnection, IDisposable
{
    private readonly ConnectionFactory _factory;
    private readonly ILogger<RabbitMqConnection> _logger;
    private readonly object _sync = new();
    private IConnection? _connection;

    public RabbitMqConnection(IOptions<RabbitMqOptions> options, ILogger<RabbitMqConnection> logger)
    {
        var o = options.Value;
        _logger = logger;
        _factory = new ConnectionFactory
        {
            HostName = o.HostName,
            Port = o.Port,
            UserName = o.UserName,
            Password = o.Password,
            VirtualHost = o.VirtualHost,
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = true,
            ClientProvidedName = AppDomain.CurrentDomain.FriendlyName
        };
        if (!string.IsNullOrWhiteSpace(o.Uri))
        {
            _factory.Uri = new Uri(o.Uri);   // host, port, credentials, vhost and TLS (amqps) in one value
        }
    }

    /// <remarks>
    /// The connection is created once and then owned by the client's automatic recovery. It must never be
    /// disposed and replaced while the broker is unreachable: that would silently kill the consumers that
    /// live on it. While recovery is in progress CreateModel throws, and callers (outbox, consumer) retry.
    /// </remarks>
    public IModel CreateChannel()
    {
        IConnection connection;
        lock (_sync)
        {
            if (_connection is null)
            {
                _logger.LogInformation("Connecting to RabbitMQ at {Host}:{Port}", _factory.HostName, _factory.Port);
                _connection = _factory.CreateConnection();
            }

            connection = _connection;
        }

        return connection.CreateModel();
    }

    public void Dispose() => _connection?.Dispose();
}
