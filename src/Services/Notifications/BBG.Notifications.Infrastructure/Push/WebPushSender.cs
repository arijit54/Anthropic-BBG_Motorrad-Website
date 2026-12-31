using System.Net;
using System.Text.Json;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.Infrastructure.Push;

/// <summary>
/// Standard Web Push (RFC 8030/8291/8292): the payload is encrypted for the browser and signed with
/// our VAPID key. The website's service worker shows it. Urgency "high" and the collapse key as topic,
/// so a resolution replaces an alert that has not been delivered yet.
/// </summary>
internal sealed class WebPushSender(HttpClient http, IOptions<PushOptions> options, ILogger<WebPushSender> logger) : IPushSender
{
    private readonly PushServiceClient _client = new(http)
    {
        DefaultAuthentication = new VapidAuthentication(options.Value.WebPush.PublicKey, options.Value.WebPush.PrivateKey)
        {
            Subject = options.Value.WebPush.Subject
        },
        DefaultAuthenticationScheme = VapidAuthenticationScheme.Vapid
    };

    public PushPlatform Platform => PushPlatform.WebPush;

    public async Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken cancellationToken)
    {
        var subscription = new PushSubscription { Endpoint = device.Token };
        subscription.SetKey(PushEncryptionKeyName.P256DH, device.P256dh);
        subscription.SetKey(PushEncryptionKeyName.Auth, device.Auth);

        var message = new PushMessage(JsonSerializer.Serialize(new
        {
            title = payload.Title,
            body = payload.Body,
            link = payload.Link,
            tag = payload.CollapseKey,
            category = payload.Category.ToString(),
            ring = payload.Ring
        }))
        {
            Topic = payload.CollapseKey,
            Urgency = PushMessageUrgency.High,
            TimeToLive = payload.Category == NotificationCategory.BikeReminder ? 604_800 : 3600 // a reminder still matters days later
        };

        try
        {
            await _client.RequestPushMessageDeliveryAsync(subscription, message, cancellationToken);
            return PushOutcome.Delivered;
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return PushOutcome.DeviceGone; // the subscription expired or the user revoked permission
        }
        catch (PushServiceClientException ex)
        {
            logger.LogWarning("Web Push rejected a push ({Status}): {Message}", (int)ex.StatusCode, ex.Message);
            return PushOutcome.Failed;
        }
    }
}
