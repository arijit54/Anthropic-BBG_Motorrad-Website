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
/// Firebase Cloud Messaging HTTP v1, to the Android app. High priority, so a sleeping phone gets it at once;
/// the app uses the collapse key as notification tag, so a later message replaces the alert.
/// </summary>
internal sealed class FcmPushSender(HttpClient http, IFcmAccessTokenSource tokens, IOptions<PushOptions> options, ILogger<FcmPushSender> logger) : IPushSender
{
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

    /// <summary>
    /// Data only, so the app shows it itself (BbgMessagingService) even when it was closed: Android would show a
    /// ready-made notification once, and only the app can keep the alarm ringing.
    /// </summary>
    internal static object BuildMessage(string token, PushPayload p) => new
    {
        token,
        data = new Dictionary<string, string>
        {
            ["title"] = p.Title,
            ["body"] = p.Body,
            ["link"] = p.Link,
            // Apps before 1.16 know only this category as an everyday message; any other sounds like an SOS there.
            ["category"] = p.Category == NotificationCategory.BikeReminder ? nameof(NotificationCategory.AppUpdate) : p.Category.ToString(),
            ["kind"] = p.Category.ToString(),
            ["collapseKey"] = p.CollapseKey,
            ["ring"] = p.Ring ? "true" : "false"
        },
        android = new { priority = "HIGH", collapse_key = p.CollapseKey, ttl = p.Category is NotificationCategory.AppUpdate or NotificationCategory.BikeReminder ? "604800s" : "3600s" } // these still matter when the phone is back on a week later
    };
}
