using BBG.BuildingBlocks.Common.Results;

namespace BBG.Identity.Domain;

public static class IdentityErrors
{
    public static readonly Error InvalidEmail = Error.Validation("identity.invalid_email", "A valid e-mail address is required.");
    public static readonly Error InvalidDisplayName = Error.Validation("identity.invalid_display_name", $"Display name must be 1-{UserAccount.MaxDisplayNameLength} characters.");
    public static readonly Error WeakPassword = Error.Validation("identity.weak_password", "Password must be at least 10 characters and contain a letter and a digit.");
    public static readonly Error EmailTaken = Error.Conflict("identity.email_taken", "An account with this e-mail already exists.");
    public static readonly Error InvalidCredentials = Error.Validation("identity.invalid_credentials", "E-mail or password is incorrect.");
    public static readonly Error InvalidOrExpiredLink = Error.Validation("identity.invalid_link", "This link has expired or was already used. Ask for a new one.");
    public static readonly Error WrongCurrentPassword = Error.Validation("identity.wrong_current_password", "Your current password is incorrect.");
    public static readonly Error SamePassword = Error.Validation("identity.same_password", "Choose a password different from your current one.");
    public static readonly Error TooSoon = Error.Conflict("identity.too_soon", "We just sent you an e-mail. Wait a minute before asking for another.");
    public static readonly Error AccountNotFound = Error.NotFound("identity.account_not_found", "Account not found.");
    public static readonly Error WrongPassword = Error.Validation("identity.wrong_password", "That password is incorrect.");
    public static readonly Error ErasureIncomplete = Error.Unavailable("identity.erasure_incomplete",
        "Part of the club's system couldn't be reached, so your account is still here. Try again in a minute: what was already erased stays erased.");
    public static readonly Error RiderErasureIncomplete = Error.Unavailable("identity.rider_erasure_incomplete",
        "Part of the club's system couldn't be reached, so the rider's account is still here. Try again in a minute: what was already erased stays erased.");
    public static readonly Error CannotRemoveYourself = Error.Conflict("identity.cannot_remove_yourself", "To delete your own account, use Delete account on your profile.");
    public static readonly Error CannotRemoveCaptain = Error.Conflict("identity.cannot_remove_captain", "This rider is a captain. Remove them as captain first.");
    public static readonly Error CannotDemoteYourself = Error.Conflict("identity.cannot_demote_yourself", "You can't change your own captain role. Ask another captain, so the club always has one.");
    public static readonly Error CaptainsOnly = Error.Forbidden("identity.captains_only", "Only ride captains can do this.");
    public static readonly Error SessionTooOld = Error.Conflict("identity.session_too_old", "Please sign in again.");
    public static readonly Error InvalidClient = Error.Forbidden("identity.invalid_client", "Unknown service client or wrong secret.");
}
