using System.Net;
using System.Text;
using System.Text.Json;
using BBG.Web.UI.Api;

namespace BBG.Web.UI.Auth;

/// <summary>
/// Keeps a rider signed in through a long day: while there is signal, the access token is swapped for a fresh one
/// well before it runs out, so hours without signal don't end in a sign-in page. Identity decides how long that may go on.
/// </summary>
public sealed class SessionKeeper(ITokenStore tokens, IIdentityApi identity)
{
    public static readonly TimeSpan RenewAfter = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan TryAgainAfter = TimeSpan.FromMinutes(2);

    private DateTimeOffset _nextTry = DateTimeOffset.MinValue;
    private string? _final; // a token Identity will not renew: asking again changes nothing

    /// <summary>Cheap to call often. Never throws: without signal the current token simply stays.</summary>
    public async Task KeepAsync(CancellationToken ct = default)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (now < _nextTry) return;
            var token = await tokens.GetAsync();
            if (string.IsNullOrEmpty(token) || token == _final || IssuedAt(token) is not { } issued || now - issued < RenewAfter) return;

            _nextTry = now + TryAgainAfter;
            var renewed = await identity.RenewSessionAsync(ct);
            // Signed out, or in as someone else, while waiting: leave that alone.
            if (await tokens.GetAsync() != token) return;
            if (renewed.IsSuccess) await tokens.SetAsync(renewed.Value!.AccessToken);
            else if (renewed.Status is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Unauthorized) _final = token;
        }
        catch (Exception) { /* no signal: try again later */ }
    }

    internal static DateTimeOffset? IssuedAt(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length != 3) return null;
        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '='))));
        return doc.RootElement.TryGetProperty("iat", out var iat) && iat.TryGetInt64(out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
    }
}
