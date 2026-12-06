using BBG.Notifications.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Application.Channels;

public interface INotificationDispatcher
{
    Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken cancellationToken);
    Task BroadcastAsync(NotificationMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Resolves recipients and fans a message out to every registered channel, one channel at a time
/// across all recipients, in registration order. Push is registered first, so for an SOS every
/// rider's phone buzzes before the slower channels (e-mail) start.
/// </summary>
internal sealed class NotificationDispatcher(
    IEnumerable<INotificationChannel> channels,
    IMemberContactDirectory directory,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    private readonly IReadOnlyList<INotificationChannel> _channels = channels.ToList();

    public async Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken cancellationToken)
    {
        var contacts = new List<RecipientContact>();
        foreach (var memberId in memberIds.Distinct())
        {
            var contact = await directory.FindAsync(memberId, cancellationToken);
            if (contact is null)
            {
                logger.LogWarning("Member {MemberId} has no profile; skipping {Category}", memberId, message.Category);
                continue;
            }
            contacts.Add(contact);
        }

        await DeliverAsync(contacts, message, cancellationToken);
    }

    public async Task BroadcastAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        var contacts = new List<RecipientContact>();
        await foreach (var contact in directory.GetAllAsync(cancellationToken)) contacts.Add(contact);
        await DeliverAsync(contacts, message, cancellationToken);
    }

    private async Task DeliverAsync(IReadOnlyList<RecipientContact> contacts, NotificationMessage message, CancellationToken cancellationToken)
    {
        foreach (var channel in _channels)
        {
            foreach (var contact in contacts)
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
}
