namespace BBG.BuildingBlocks.Http;

/// <summary>Client-credentials used by this service to obtain a machine token from the Identity service.</summary>
public sealed class ServiceAuthOptions
{
    public const string SectionName = "ServiceAuth";

    /// <summary>Absolute URL of the Identity service's internal token endpoint.</summary>
    public string TokenEndpoint { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}
