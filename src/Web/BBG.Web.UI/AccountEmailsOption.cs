namespace BBG.Web.UI;

/// <summary>
/// Whether the club sends account e-mails (confirm your address, reset your password). Off until the
/// Notifications service has a mail provider: while off, the pages do not promise e-mails that never arrive
/// (no confirmation reminder, no "Forgot password?" links, no confirmed/not confirmed badge).
/// The website reads it from "AccountEmails" in its appsettings.json (ACCOUNT_EMAILS=true in
/// deploy/render/build-website.sh); the app from the AccountEmails build setting (-p:AccountEmails=true).
/// </summary>
public sealed class AccountEmailsOption
{
    public bool Enabled { get; set; }
}
