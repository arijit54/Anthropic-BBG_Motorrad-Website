using BBG.Contracts.Identity;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.IntegrationEvents;

namespace BBG.Notifications.UnitTests;

public class AccountEmailTests
{
    private sealed class Outbox : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];
        public Task SendAsync(string toAddress, string toName, string subject, string body, CancellationToken ct)
        {
            Sent.Add((toAddress, subject, body));
            return Task.CompletedTask;
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_verification_email_carries_the_link_and_how_long_it_works()
    {
        var mail = new Outbox();
        await new EmailVerificationSender(mail).HandleAsync(
            new EmailVerificationRequested(Guid.NewGuid(), "asha@bbg.example", "Asha", "https://bbg.example/verify-email?token=abc", Now.AddHours(24)) { OccurredOn = Now },
            CancellationToken.None);

        var (to, subject, body) = Assert.Single(mail.Sent);
        Assert.Equal("asha@bbg.example", to);
        Assert.Contains("Confirm your e-mail", subject);
        Assert.Contains("https://bbg.example/verify-email?token=abc", body);
        Assert.Contains("24 hours", body);
    }

    [Fact]
    public async Task The_reset_email_carries_the_link_and_says_it_works_for_an_hour()
    {
        var mail = new Outbox();
        await new PasswordResetSender(mail).HandleAsync(
            new PasswordResetRequested(Guid.NewGuid(), "asha@bbg.example", "Asha", "https://bbg.example/reset-password?token=xyz", Now.AddHours(1)) { OccurredOn = Now },
            CancellationToken.None);

        var body = Assert.Single(mail.Sent).Body;
        Assert.Contains("https://bbg.example/reset-password?token=xyz", body);
        Assert.Contains("1 hour", body);
    }

    [Fact]
    public async Task The_password_changed_notice_says_when_and_what_to_do_if_it_was_not_you()
    {
        var mail = new Outbox();
        await new PasswordChangedSender(mail).HandleAsync(new PasswordChanged(Guid.NewGuid(), "asha@bbg.example", "Asha", Now, ViaResetLink: false), CancellationToken.None);

        var body = Assert.Single(mail.Sent).Body;
        Assert.Contains("Mon 7 Dec 2026, 10:00 UTC", body);
        Assert.Contains("Forgot password?", body);
    }
}
