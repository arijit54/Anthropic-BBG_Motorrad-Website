using BBG.BuildingBlocks.Common.Results;

namespace BBG.Registrations.Domain;

public static class RegistrationErrors
{
    public static readonly Error NotFound = Error.NotFound("registrations.not_found", "Registration not found.");
    public static readonly Error AlreadyRegistered = Error.Conflict("registrations.already_registered", "You already have an active registration for this ride.");
    public static readonly Error ProfileRequired = Error.Validation("registrations.profile_required", "Complete your member profile before registering for rides.");
    public static readonly Error RideNotFound = Error.NotFound("registrations.ride_not_found", "Ride not found.");
    public static readonly Error RideNotOpen = Error.Conflict("registrations.ride_not_open", "This ride is not open for registration.");
    public static readonly Error NotCancellable = Error.Conflict("registrations.not_cancellable", "Only pending, waitlisted or confirmed registrations can be cancelled.");
    public static readonly Error InvalidTransition = Error.Conflict("registrations.invalid_transition", "The registration is no longer waiting for a decision.");

    public static readonly Error RosterForbidden =
        Error.Forbidden("registrations.roster_forbidden", "Only the ride's captains and riders registered for it can see who's riding.");

    public static Error DependencyUnavailable(string service) =>
        Error.Unavailable("registrations.dependency_unavailable", $"The {service} service is temporarily unavailable. Please try again.");
}
