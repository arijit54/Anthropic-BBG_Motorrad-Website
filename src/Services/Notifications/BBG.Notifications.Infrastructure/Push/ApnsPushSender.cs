using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.Infrastructure.Push;

/// <summary>
/// Signs the short-lived bearer token APNs asks for (an ES256 JWT from the team's .p8 key). Apple
/// refuses tokens older than an hour and also refuses new ones more often than every 20 minutes, so
/// one token is reused for 40 minutes.
/// </summary>
internal sealed class ApnsTokenSigner(IOptions<PushOptions> options, TimeProvider clock) : IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(40);
    private readonly Lock _gate = new();
    private readonly Lazy<ECDsa> _key = new(() =>
    {
        var key = ECDsa.Create();
        key.ImportFromPem(options.Value.Apns.PrivateKey!.Replace("\\n", "\n"));
        return key;
    });
    private (string Token, DateTimeOffset IssuedAt)? _current;

    public string Current()
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (_current is { } c && now - c.IssuedAt < Lifetime) return c.Token;
            var token = Sign(options.Value.Apns, _key.Value, now);
            _current = (token, now);
            return token;
        }
    }

    internal static string Sign(ApnsOptions apns, ECDsa key, DateTimeOffset now)
    {
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = apns.KeyId }));
        var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { iss = apns.TeamId, iat = now.ToUnixTimeSeconds() }));
        var signature = key.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{header}.{claims}.{Base64Url(signature)}";
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public void Dispose()
    {
        if (_key.IsValueCreated) _key.Value.Dispose();
    }
}

/// <summary>
/// Apple Push Notification service over HTTP/2, straight from the server (no Firebase on iPhone). SOS
/// alerts are time-sensitive, so they break through Focus modes, and carry the collapse key so a
/// resolution replaces the alert on the lock screen.
/// </summary>
internal sealed class ApnsPushSender(HttpClient http, ApnsTokenSigner signer, IOptions<PushOptions> options, ILogger<ApnsPushSender> logger) : IPushSender
{
    public PushPlatform Platform => PushPlatform.Apns;

    public async Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken cancellationToken)
    {
        if (!PushDevice.IsApnsToken(device.Token)) return PushOutcome.DeviceGone;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"3/device/{device.Token}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = JsonContent.Create(BuildPayload(payload))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("bearer", signer.Current());
        foreach (var (name, value) in Headers(options.Value.Apns.BundleId, payload)) request.Headers.TryAddWithoutValidation(name, value);

        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode) return PushOutcome.Delivered;

        var error = await response.Content.ReadAsStringAsync(cancellationToken);
        if (IsDeviceGone(response.StatusCode, error)) return PushOutcome.DeviceGone;

        logger.LogWarning("APNs rejected a push ({Status}): {Error}", (int)response.StatusCode, error.Length > 500 ? error[..500] : error);
        return PushOutcome.Failed;
    }

    internal static IEnumerable<(string Name, string Value)> Headers(string bundleId, PushPayload p)
    {
        yield return ("apns-topic", bundleId);
        yield return ("apns-push-type", "alert");
        yield return ("apns-priority", "10");
        yield return ("apns-expiration", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
        // Apple allows at most 64 bytes here.
        if (!string.IsNullOrEmpty(p.CollapseKey) && Encoding.UTF8.GetByteCount(p.CollapseKey) <= 64) yield return ("apns-collapse-id", p.CollapseKey);
    }

    /// <summary>
    /// The app was uninstalled (410 Unregistered), or the token is not one of this app's: malformed, for
    /// another app, or from the other environment (sandbox vs production).
    /// </summary>
    internal static bool IsDeviceGone(HttpStatusCode status, string error) => status switch
    {
        HttpStatusCode.Gone => true,
        HttpStatusCode.BadRequest => error.Contains("BadDeviceToken", StringComparison.Ordinal) || error.Contains("DeviceTokenNotForTopic", StringComparison.Ordinal),
        _ => false
    };

    internal static object BuildPayload(PushPayload p) => new Dictionary<string, object>
    {
        ["aps"] = new Dictionary<string, object>
        {
            ["alert"] = new { title = p.Title, body = p.Body },
            ["sound"] = "default",
            ["interruption-level"] = "time-sensitive",
            ["thread-id"] = p.Category.ToString()
        },
        ["link"] = p.Link,
        ["category"] = p.Category.ToString(),
        ["collapseKey"] = p.CollapseKey
    };
}
