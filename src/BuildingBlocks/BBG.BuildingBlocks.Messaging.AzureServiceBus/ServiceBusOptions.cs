namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

public sealed class ServiceBusOptions
{
    public const string SectionName = "ServiceBus";

    /// <summary>The namespace's host, e.g. <c>bbgmotorrad-bus.servicebus.windows.net</c>. Signs in with an Azure identity, no password.</summary>
    public string? FullyQualifiedNamespace { get; set; }

    /// <summary>Alternative to <see cref="FullyQualifiedNamespace"/>: a connection string with a key (e.g. the local emulator).</summary>
    public string? ConnectionString { get; set; }

    /// <summary>Client id of the user-assigned managed identity to sign in with; empty uses the default Azure credential chain.</summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>Topic shared by all services. Each message's subject is the event name.</summary>
    public string TopicName { get; set; } = "bbg.events";

    /// <summary>This service's subscription on the topic (one per consuming service, competing consumers when scaled out).</summary>
    public string SubscriptionName { get; set; } = string.Empty;

    /// <summary>In-process attempts before a message is dead-lettered.</summary>
    public int MaxDeliveryAttempts { get; set; } = 3;

    public int PrefetchCount { get; set; } = 10;

    /// <summary>Keep the subscription's filter rules in step with the events this service handles (needs the Manage right).</summary>
    public bool ManageRules { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(FullyQualifiedNamespace) || !string.IsNullOrWhiteSpace(ConnectionString);
}
