using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace BBG.Web.UI.Auth;

/// <summary>
/// Derives the UI's signed-in state from the stored JWT. The token is NOT validated here (the browser
/// cannot be trusted); every API call is validated by the services. This only drives what the UI shows.
/// </summary>
public sealed class JwtAuthenticationStateProvider(ITokenStore tokens) : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        // Whatever goes wrong reading or parsing the token (a broken keystore, a mangled token), the visitor is
        // simply signed out: the pages must never wait forever on "Authorizing…".
        try
        {
            return await ReadStateAsync();
        }
        catch (Exception)
        {
            try { await tokens.ClearAsync(); } catch (Exception) { /* nothing more to do */ }
            return Anonymous;
        }
    }

    private async Task<AuthenticationState> ReadStateAsync()
    {
        // A token store that never answers (a stuck device keystore) counts as signed out after a few seconds.
        var read = tokens.GetAsync().AsTask();
        if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(8))) != read) return Anonymous;
        var token = await read;
        if (string.IsNullOrEmpty(token)) return Anonymous;

        var claims = ParseClaims(token);
        var exp = claims.FirstOrDefault(c => c.Type == "exp")?.Value;
        if (exp is null || DateTimeOffset.FromUnixTimeSeconds(long.Parse(exp)) <= DateTimeOffset.UtcNow)
        {
            await tokens.ClearAsync();
            return Anonymous;
        }

        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt", "name", "role")));
    }

    public async Task SignInAsync(string token)
    {
        await tokens.SetAsync(token);
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    public async Task SignOutAsync()
    {
        await tokens.ClearAsync();
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }

    private static List<Claim> ParseClaims(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length != 3) return [];

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');

        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        var claims = new List<Claim>();
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                claims.AddRange(property.Value.EnumerateArray().Select(v => new Claim(property.Name, v.ToString())));
            }
            else
            {
                claims.Add(new Claim(property.Name, property.Value.ToString()));
            }
        }

        return claims;
    }
}
