using Microsoft.Extensions.Configuration;

namespace BBG.BuildingBlocks.Web.Hosting;

/// <summary>
/// Lets a service run against one hosted Postgres given as a single URL. If DATABASE_URL is set it becomes
/// the service's connection string (each service still keeps its tables in its own schema with its own
/// migration history); any connection string given as a URL is converted to Npgsql's keyword form.
/// </summary>
public static class HostedDatabaseConfiguration
{
    public const string DatabaseUrlKey = "DATABASE_URL";

    public static IConfigurationBuilder AddHostedDatabaseUrl(this IConfigurationManager configuration)
    {
        var shared = configuration[DatabaseUrlKey];
        var overrides = new Dictionary<string, string?>();
        foreach (var entry in configuration.GetSection("ConnectionStrings").GetChildren())
        {
            var value = string.IsNullOrWhiteSpace(shared) ? entry.Value : shared;
            if (PostgresUrl.IsUrl(value) || !string.IsNullOrWhiteSpace(shared))
            {
                overrides[entry.Path] = PostgresUrl.ToConnectionString(value!);
            }
        }

        return overrides.Count == 0 ? configuration : configuration.AddInMemoryCollection(overrides);
    }
}
