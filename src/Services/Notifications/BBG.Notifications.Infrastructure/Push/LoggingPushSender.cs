using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.Infrastructure.Push;

/// <summary>Development stand-in for a platform with no credentials: logs what would have been pushed.</summary>
internal sealed class LoggingPushSender(PushPlatform platform, ILogger<LoggingPushSender> logger) : IPushSender
{
    public PushPlatform Platform => platform;

    public Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken cancellationToken)
    {
        logger.LogInformation("[push:{Platform}] to member {MemberId} device …{Token} | {Title} | {Body} | link={Link} key={Key} ring={Ring}",
            platform, device.MemberId, device.Token[^Math.Min(8, device.Token.Length)..], payload.Title, payload.Body, payload.Link, payload.CollapseKey, payload.Ring);
        return Task.FromResult(PushOutcome.Delivered);
    }
}

internal sealed class PushConfiguration(IOptions<PushOptions> options) : IPushConfiguration
{
    public PushConfigDto Describe()
    {
        var o = options.Value;
        var platforms = new List<string>();
        if (o.Fcm.IsConfigured || o.LogWhenNotConfigured) platforms.Add("fcm");
        if (o.WebPush.IsConfigured) platforms.Add("webpush");
        if (o.Apns.IsConfigured || o.LogWhenNotConfigured) platforms.Add("apns");
        return new PushConfigDto(o.WebPush.IsConfigured ? o.WebPush.PublicKey : null, platforms);
    }
}
