using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Application.Channels;

/// <summary>
/// Push to every device the member registered (phone app, browsers). Only messages that carry
/// <see cref="PushContent"/> are pushed. Devices the push service reports as gone are forgotten.
/// </summary>
internal sealed class PushNotificationChannel(
    IPushDeviceRepository devices,
    IEnumerable<IPushSender> senders,
    IUnitOfWork unitOfWork,
    ILogger<PushNotificationChannel> logger) : INotificationChannel
{
    private readonly IReadOnlyList<IPushSender> _senders = senders.ToList();

    public string Name => "push";

    public Task DeliverAsync(RecipientContact recipient, NotificationMessage message, CancellationToken cancellationToken) =>
        message.Push is { } push
            ? PushAsync(recipient.MemberId, message.Title, push, message.Category, _ => true, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Pushes to the member's devices on the platforms <paramref name="to"/> accepts.</summary>
    public async Task PushAsync(
        Guid memberId, string title, PushContent push, NotificationCategory category, Func<PushPlatform, bool> to, CancellationToken cancellationToken)
    {
        var targets = (await devices.ListForMemberAsync(memberId, cancellationToken)).Where(d => to(d.Platform)).ToList();
        await PushAsync(targets, new PushPayload(title, push.Body, push.Link, push.CollapseKey, category, push.Ring), cancellationToken);
    }

    /// <summary>Pushes to every device on one platform, whoever it belongs to.</summary>
    public async Task<(int Sent, int Delivered)> PushToPlatformAsync(
        PushPlatform platform, string title, PushContent push, NotificationCategory category, CancellationToken cancellationToken)
    {
        var targets = await devices.ListForPlatformAsync(platform, cancellationToken);
        return (targets.Count, await PushAsync(targets, new PushPayload(title, push.Body, push.Link, push.CollapseKey, category, push.Ring), cancellationToken));
    }

    private async Task<int> PushAsync(IReadOnlyList<PushDevice> targets, PushPayload payload, CancellationToken cancellationToken)
    {
        if (targets.Count == 0) return 0;

        var outcomes = await Task.WhenAll(targets.Select(async device =>
        {
            var sender = _senders.FirstOrDefault(s => s.Platform == device.Platform);
            if (sender is null) return (device, PushOutcome.Failed);
            try
            {
                return (device, await sender.SendAsync(device, payload, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "{Platform} push to a device of member {MemberId} failed", device.Platform, device.MemberId);
                return (device, PushOutcome.Failed);
            }
        }));

        var gone = outcomes.Where(o => o.Item2 == PushOutcome.DeviceGone).Select(o => o.device).ToList();
        var delivered = outcomes.Count(o => o.Item2 == PushOutcome.Delivered);
        if (gone.Count == 0) return delivered;

        foreach (var device in gone) devices.Remove(device);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Forgot {Count} push device(s) that are no longer reachable (members {MemberIds})", gone.Count, gone.Select(d => d.MemberId).Distinct());
        return delivered;
    }
}
