using BBG.Notifications.Application.Abstractions;

namespace BBG.Notifications.Application.Channels;

internal sealed class EmailNotificationChannel(IEmailSender emailSender) : INotificationChannel
{
    public string Name => "email";

    public Task DeliverAsync(RecipientContact recipient, NotificationMessage message, CancellationToken cancellationToken) =>
        emailSender.SendAsync(recipient.Email, recipient.FullName, $"BBG Motorrad · {message.Title}",
            $"Hi {recipient.FullName},\n\n{message.Body}\n\nRide safe,\nBBG Motorrad", cancellationToken);
}
