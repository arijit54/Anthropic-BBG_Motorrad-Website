using BBG.Notifications.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Application.Channels;

public interface INotificationDispatcher
{
    Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken cancellationToken);
    Task BroadcastAsync(NotificationMessage message, CancellationToken cancellationToken);
}

/// <summary>Resolves recipients and fans a message out to every registered channel.</summary>
internal sealed class NotificationDispatcher(
    IEnumerable<INotificationChannel> channels,
    IMemberContactDirectory directory,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    private readonly IReadOnlyList<INotificationChannel> _channels = channels.ToList();

    public async Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken cancellationToken)
    {
        foreach (var memberId in memberIds.Distinct())
        {
            var contact = await directory.FindAsync(memberId, cancellationToken);
            if (contact is null)
            {
                logger.LogWarning("Member {MemberId} has no profile; skipping {Category}", memberId, message.Category);
                continue;
            }

            await DeliverAsync(contact, message, cancellationToken);
        }
    }

    public async Task BroadcastAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        await foreach (var contact in directory.GetAllAsync(cancellationToken))
        {
            await DeliverAsync(contact, message, cancellationToken);
        }
    }

    private async Task DeliverAsync(RecipientContact contact, NotificationMessage message, CancellationToken cancellationToken)
    {
        foreach (var channel in _channels)
        {
            try
            {
                await channel.DeliverAsync(contact, message, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One failing channel (e.g. SMTP down) must not block the others; the in-app inbox is the durable record.
                logger.LogError(ex, "Channel {Channel} failed for member {MemberId}", channel.Name, contact.MemberId);
            }
        }
    }
}
