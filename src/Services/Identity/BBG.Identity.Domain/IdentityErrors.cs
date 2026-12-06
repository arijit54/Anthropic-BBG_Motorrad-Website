using BBG.BuildingBlocks.Common.Results;

namespace BBG.Identity.Domain;

public static class IdentityErrors
{
    public static readonly Error InvalidEmail = Error.Validation("identity.invalid_email", "A valid e-mail address is required.");
    public static readonly Error InvalidDisplayName = Error.Validation("identity.invalid_display_name", $"Display name must be 1-{UserAccount.MaxDisplayNameLength} characters.");
    public static readonly Error WeakPassword = Error.Validation("identity.weak_password", "Password must be at least 10 characters and contain a letter and a digit.");
    public static readonly Error EmailTaken = Error.Conflict("identity.email_taken", "An account with this e-mail already exists.");
    public static readonly Error InvalidCredentials = Error.Validation("identity.invalid_credentials", "E-mail or password is incorrect.");
    public static readonly Error InvalidClient = Error.Forbidden("identity.invalid_client", "Unknown service client or wrong secret.");
}
