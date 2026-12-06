using System.Net;
using System.Net.Mail;
using BBG.Notifications.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>"Log" (development: write to the log) or "Smtp".</summary>
    public string Provider { get; set; } = "Log";
    public string FromAddress { get; set; } = "rides@bbg-motorrad.example";
    public string FromName { get; set; } = "BBG Motorrad";
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public bool SmtpEnableSsl { get; set; } = true;
    public string? SmtpUserName { get; set; }
    public string? SmtpPassword { get; set; }
}

internal sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string toAddress, string toName, string subject, string body, CancellationToken cancellationToken)
    {
        logger.LogInformation("[email] To: {Name} <{Address}> | {Subject}\n{Body}", toName, toAddress, subject, body);
        return Task.CompletedTask;
    }
}

internal sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(string toAddress, string toName, string subject, string body, CancellationToken cancellationToken)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.SmtpHost, o.SmtpPort) { EnableSsl = o.SmtpEnableSsl };
        if (!string.IsNullOrEmpty(o.SmtpUserName))
        {
            client.Credentials = new NetworkCredential(o.SmtpUserName, o.SmtpPassword);
        }

        using var message = new MailMessage(new MailAddress(o.FromAddress, o.FromName), new MailAddress(toAddress, toName))
        {
            Subject = subject,
            Body = body
        };
        await client.SendMailAsync(message, cancellationToken);
    }
}
