using System.Text.Json;

namespace BBG.BuildingBlocks.Messaging.Abstractions;

public static class IntegrationEventSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(IntegrationEvent integrationEvent) =>
        JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), Options);

    public static TEvent Deserialize<TEvent>(string payload) where TEvent : IntegrationEvent =>
        JsonSerializer.Deserialize<TEvent>(payload, Options)
        ?? throw new InvalidOperationException($"Could not deserialize {typeof(TEvent).Name}.");
}
