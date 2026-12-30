namespace BBG.Identity.Infrastructure.Security;

public sealed class JwtIssuerOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "bbg-identity";
    public string Audience { get; set; } = "bbg-motorrad";
    public string SigningKey { get; set; } = string.Empty;
    public TimeSpan UserTokenLifetime { get; set; } = TimeSpan.FromHours(8);
    public TimeSpan ServiceTokenLifetime { get; set; } = TimeSpan.FromMinutes(30);
}

public sealed class ServiceClientsOptions
{
    public const string SectionName = "ServiceClients";
    /// <summary>clientId → secret. Supply secrets from a secret store outside development.</summary>
    public Dictionary<string, string> Clients { get; set; } = new();
}

public sealed class BootstrapOptions
{
    public const string SectionName = "Bootstrap";
    /// <summary>E-mails that receive the admin (ride captain) role: on sign-up, or for existing accounts when the service starts. One entry may hold several, separated by commas.</summary>
    public List<string> AdminEmails { get; set; } = [];
}
