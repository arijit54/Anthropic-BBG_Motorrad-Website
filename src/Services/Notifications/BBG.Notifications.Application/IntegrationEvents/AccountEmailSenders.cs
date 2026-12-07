using System.Globalization;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Identity;
using BBG.Notifications.Application.Abstractions;

namespace BBG.Notifications.Application.IntegrationEvents;

// E-mails about the account itself go straight to the account's address: the member may not have a profile yet,
// and the links carry one-time codes, so they never go to the in-app inbox or a push notification.

internal static class AccountEmail
{
    public const string SignOff = "\n\nRide safe,\nBBG MOTORRAD";

    public static string Lifetime(DateTimeOffset expiresAt, DateTimeOffset sentAt)
    {
        var hours = (int)Math.Round((expiresAt - sentAt).TotalHours);
        return hours <= 1 ? "1 hour" : $"{hours} hours";
    }
}

public sealed class EmailVerificationSender(IEmailSender email) : IIntegrationEventHandler<EmailVerificationRequested>
{
    public Task HandleAsync(EmailVerificationRequested e, CancellationToken cancellationToken) =>
        email.SendAsync(e.Email, e.DisplayName, "BBG MOTORRAD · Confirm your e-mail address",
            $"Hi {e.DisplayName},\n\n" +
            "Welcome to BBG MOTORRAD! Please confirm this is your e-mail address, so ride updates and SOS alerts reach you " +
            "and you can always get back into your account:\n\n" +
            $"{e.VerifyUrl}\n\n" +
            $"The link works for {AccountEmail.Lifetime(e.ExpiresAt, e.OccurredOn)}. If you did not sign up, ignore this e-mail." +
            AccountEmail.SignOff,
            cancellationToken);
}

public sealed class PasswordResetSender(IEmailSender email) : IIntegrationEventHandler<PasswordResetRequested>
{
    public Task HandleAsync(PasswordResetRequested e, CancellationToken cancellationToken) =>
        email.SendAsync(e.Email, e.DisplayName, "BBG MOTORRAD · Reset your password",
            $"Hi {e.DisplayName},\n\n" +
            "Someone (hopefully you) asked to reset the password of your BBG MOTORRAD account. Choose a new one here:\n\n" +
            $"{e.ResetUrl}\n\n" +
            $"The link works once, for {AccountEmail.Lifetime(e.ExpiresAt, e.OccurredOn)}. If you did not ask for this, ignore this e-mail: " +
            "your password stays as it is." +
            AccountEmail.SignOff,
            cancellationToken);
}

public sealed class PasswordChangedSender(IEmailSender email) : IIntegrationEventHandler<PasswordChanged>
{
    public Task HandleAsync(PasswordChanged e, CancellationToken cancellationToken) =>
        email.SendAsync(e.Email, e.DisplayName, "BBG MOTORRAD · Your password was changed",
            $"Hi {e.DisplayName},\n\n" +
            $"The password of your BBG MOTORRAD account was {(e.ViaResetLink ? "reset with a link sent to this address" : "changed")} " +
            $"on {e.ChangedAt.UtcDateTime.ToString("ddd d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)} UTC.\n\n" +
            "If this was you, there is nothing to do. If it was not, reset your password straight away with \"Forgot password?\" " +
            "on the sign-in page, and tell a ride captain." +
            AccountEmail.SignOff,
            cancellationToken);
}
