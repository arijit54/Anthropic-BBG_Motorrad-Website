using System.Text;

namespace BBG.BuildingBlocks.Web.Hosting;

/// <summary>
/// Hosted Postgres providers (Neon, Render, Supabase, ...) hand out a URL such as
/// <c>postgresql://user:pass@host/db?sslmode=require</c>, while Npgsql expects keyword form
/// (<c>Host=...;Database=...</c>). This converts one to the other so the provider's value can be pasted as-is.
/// </summary>
public static class PostgresUrl
{
    public static bool IsUrl(string? value) => Extract(value) is not null;

    /// <summary>Returns keyword form; a value that is not a URL is returned unchanged.</summary>
    public static string ToConnectionString(string value)
    {
        var url = Extract(value);
        if (url is null) return value;

        var uri = new Uri(url);
        var parts = new List<string> { $"Host={uri.Host}" };
        if (!uri.IsDefaultPort && uri.Port > 0) parts.Add($"Port={uri.Port}");

        var database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        if (database.Length > 0) parts.Add($"Database={Quote(database)}");

        var userInfo = uri.UserInfo.Split(':', 2);
        if (userInfo[0].Length > 0) parts.Add($"Username={Quote(Uri.UnescapeDataString(userInfo[0]))}");
        if (userInfo.Length > 1)
        {
            var password = Uri.UnescapeDataString(userInfo[1]);
            // Dashboards show the password as stars until you reveal it; copying then copies the stars.
            if (password.Length > 0 && password.All(c => c == '*'))
            {
                throw new InvalidOperationException(
                    "The database URL contains a hidden password (only '*' characters). In the provider's dashboard, " +
                    "reveal the password (eye icon) before copying the connection string, then set the URL again.");
            }

            parts.Add($"Password={Quote(password)}");
        }

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(kv[0]).ToLowerInvariant();
            var val = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : string.Empty;
            switch (key)
            {
                case "sslmode": parts.Add($"SSL Mode={SslMode(val)}"); break;
                case "channel_binding": parts.Add($"Channel Binding={Capitalise(val)}"); break;
                // Other libpq options have no Npgsql equivalent that matters here; ignore them rather than fail.
            }
        }

        return string.Join(';', parts);
    }

    /// <summary>
    /// Finds the first postgres:// or postgresql:// URL in a pasted value. Provider dashboards often offer a
    /// .env snippet (DATABASE_URL="..." plus a second, pooled URL); copied whole, the quotes and the extra lines
    /// would end up inside the last setting. The URL runs to the first quote or whitespace.
    /// </summary>
    private static string? Extract(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var start = value.IndexOf("postgresql://", StringComparison.OrdinalIgnoreCase);
        if (start < 0) start = value.IndexOf("postgres://", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;

        var end = start;
        while (end < value.Length && !char.IsWhiteSpace(value[end]) && value[end] is not ('"' or '\'')) end++;
        return value[start..end];
    }

    private static string SslMode(string libpq) => libpq.ToLowerInvariant() switch
    {
        "verify-full" => "VerifyFull",
        "verify-ca" => "VerifyCA",
        _ => Capitalise(libpq)
    };

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    // Npgsql keyword values containing ';', '=' or quotes must be quoted.
    private static string Quote(string s)
    {
        if (s.IndexOfAny([';', '=', '"', '\'']) < 0 && s.Trim() == s) return s;
        var sb = new StringBuilder("\"");
        foreach (var c in s) sb.Append(c == '"' ? "\"\"" : c.ToString());
        return sb.Append('"').ToString();
    }
}
