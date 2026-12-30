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
        if (targets.Count == 0) return;

        var payload = new PushPayload(title, push.Body, push.Link, push.CollapseKey, category, push.Ring);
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
                logger.LogWarning(ex, "{Platform} push to a device of member {MemberId} failed", device.Platform, memberId);
                return (device, PushOutcome.Failed);
            }
        }));

        var gone = outcomes.Where(o => o.Item2 == PushOutcome.DeviceGone).Select(o => o.device).ToList();
        if (gone.Count == 0) return;

        foreach (var device in gone) devices.Remove(device);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Forgot {Count} push device(s) of member {MemberId} that are no longer reachable", gone.Count, memberId);
    }
}
