using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Identity;

// Identity → Notifications: e-mails about the account itself. They go to the account's own address (the member may
// have no profile yet), and the links carry one-time codes, so they are only ever e-mailed, never shown in the inbox.

/// <summary>A member signed up, or asked again, and must confirm their e-mail address.</summary>
public sealed record EmailVerificationRequested(
    Guid UserId, string Email, string DisplayName, string VerifyUrl, DateTimeOffset ExpiresAt) : IntegrationEvent;

/// <summary>Someone asked to reset the password of this account ("Forgot password").</summary>
public sealed record PasswordResetRequested(
    Guid UserId, string Email, string DisplayName, string ResetUrl, DateTimeOffset ExpiresAt) : IntegrationEvent;

/// <summary>The account's password was changed: a security notice, so an unexpected change is noticed.</summary>
public sealed record PasswordChanged(
    Guid UserId, string Email, string DisplayName, DateTimeOffset ChangedAt, bool ViaResetLink) : IntegrationEvent;
