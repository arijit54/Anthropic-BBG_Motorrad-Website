namespace BBG.BuildingBlocks.Web.Security;

public sealed class JwtValidationOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "bbg-identity";
    public string Audience { get; set; } = "bbg-motorrad";

    /// <summary>
    /// Symmetric key shared with the Identity service. Supply it from a secret store in every
    /// non-development environment (and prefer asymmetric keys + JWKS in production).
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;
}
