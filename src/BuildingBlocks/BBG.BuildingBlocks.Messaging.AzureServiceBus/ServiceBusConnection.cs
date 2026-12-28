using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

/// <summary>One Service Bus client per process (it is thread-safe and holds the AMQP connection).</summary>
internal sealed class ServiceBusConnection : IAsyncDisposable
{
    private readonly ServiceBusOptions _options;
    private readonly Lazy<TokenCredential?> _credential;
    private readonly Lazy<ServiceBusClient> _client;

    public ServiceBusConnection(IOptions<ServiceBusOptions> options)
    {
        _options = options.Value;
        _credential = new Lazy<TokenCredential?>(CreateCredential);
        _client = new Lazy<ServiceBusClient>(() => UsesConnectionString
            ? new ServiceBusClient(_options.ConnectionString)
            : new ServiceBusClient(Namespace, _credential.Value));
    }

    public ServiceBusClient Client => _client.Value;

    public ServiceBusAdministrationClient CreateAdministrationClient() => UsesConnectionString
        ? new ServiceBusAdministrationClient(_options.ConnectionString)
        : new ServiceBusAdministrationClient(Namespace, _credential.Value);

    private bool UsesConnectionString => !string.IsNullOrWhiteSpace(_options.ConnectionString);

    private string Namespace => _options.FullyQualifiedNamespace
        ?? throw new InvalidOperationException("ServiceBus:FullyQualifiedNamespace or ServiceBus:ConnectionString must be configured.");

    private TokenCredential? CreateCredential()
    {
        if (UsesConnectionString) return null;
        return string.IsNullOrWhiteSpace(_options.ManagedIdentityClientId)
            ? new DefaultAzureCredential()
            : new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(_options.ManagedIdentityClientId));
    }

    public async ValueTask DisposeAsync()
    {
        if (_client.IsValueCreated) await _client.Value.DisposeAsync();
    }
}
