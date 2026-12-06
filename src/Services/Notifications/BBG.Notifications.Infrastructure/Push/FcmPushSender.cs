using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.Infrastructure.Push;

/// <summary>Gets OAuth access tokens for FCM from a Google service account (cached and refreshed by the Google library).</summary>
public interface IFcmAccessTokenSource
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);
}

internal sealed class GoogleServiceAccountTokenSource(IOptions<PushOptions> options) : IFcmAccessTokenSource
{
    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private readonly Lazy<ITokenAccess> _credential = new(() =>
    {
        var fcm = options.Value.Fcm;
        var json = !string.IsNullOrWhiteSpace(fcm.ServiceAccountJson) ? fcm.ServiceAccountJson : File.ReadAllText(fcm.ServiceAccountFile!);
        return CredentialFactory.FromJson<ServiceAccountCredential>(json).ToGoogleCredential().CreateScoped(Scope);
    });

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken) =>
        _credential.Value.GetAccessTokenForRequestAsync(cancellationToken: cancellationToken);
}

/// <summary>
/// Firebase Cloud Messaging HTTP v1. SOS messages go out as high priority on the app's "sos" Android
/// channel (sound, heads-up) and as time-sensitive on iOS, with the collapse key as notification tag
/// so a resolution replaces the alert.
/// </summary>
internal sealed class FcmPushSender(HttpClient http, IFcmAccessTokenSource tokens, IOptions<PushOptions> options, ILogger<FcmPushSender> logger) : IPushSender
{
    public const string SosChannelId = "sos";

    public PushPlatform Platform => PushPlatform.Fcm;

    public async Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1/projects/{options.Value.Fcm.ProjectId}/messages:send")
        {
            Content = JsonContent.Create(new { message = BuildMessage(device.Token, payload) })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAccessTokenAsync(cancellationToken));

        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode) return PushOutcome.Delivered;

        var error = await response.Content.ReadAsStringAsync(cancellationToken);
        if (IsDeviceGone(response.StatusCode, error)) return PushOutcome.DeviceGone;

        logger.LogWarning("FCM rejected a push ({Status}): {Error}", (int)response.StatusCode, error.Length > 500 ? error[..500] : error);
        return PushOutcome.Failed;
    }

    /// <summary>UNREGISTERED (404), a token for another Firebase project (403), or a malformed token (400).</summary>
    internal static bool IsDeviceGone(HttpStatusCode status, string error) => status switch
    {
        HttpStatusCode.NotFound => true,
        HttpStatusCode.Forbidden => error.Contains("SENDER_ID_MISMATCH", StringComparison.Ordinal),
        HttpStatusCode.BadRequest => error.Contains("registration token", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    internal static object BuildMessage(string token, PushPayload p) => new
    {
        token,
        notification = new { title = p.Title, body = p.Body },
        data = new Dictionary<string, string>
        {
            ["link"] = p.Link,
            ["category"] = p.Category.ToString(),
            ["collapseKey"] = p.CollapseKey
        },
        android = new
        {
            priority = "HIGH",
            collapse_key = p.CollapseKey,
            ttl = "3600s",
            notification = new
            {
                channel_id = SosChannelId,
                tag = p.CollapseKey,
                sound = "default",
                default_vibrate_timings = true,
                notification_priority = "PRIORITY_MAX",
                visibility = "PUBLIC"
            }
        },
        apns = new
        {
            headers = new Dictionary<string, string> { ["apns-priority"] = "10", ["apns-collapse-id"] = p.CollapseKey },
            payload = new { aps = new Dictionary<string, object> { ["sound"] = "default", ["interruption-level"] = "time-sensitive" } }
        }
    };
}
