using BBG.BuildingBlocks.Common.Results;

namespace BBG.Tracking.Domain;

public static class TrackingErrors
{
    public static readonly Error RideNotFound = Error.NotFound("tracking.ride_not_found", "Ride not found.");
    public static readonly Error NotOnRide = Error.Forbidden("tracking.not_on_ride", "Only confirmed riders and the ride leader can see or share this ride's live data.");
    public static readonly Error NotLeader = Error.Forbidden("tracking.not_leader", "Only the ride leader can start or end live tracking.");
    public static readonly Error RideNotScheduled = Error.Conflict("tracking.ride_not_scheduled", "Live tracking is only available for scheduled rides.");
    public static readonly Error SessionNotLive = Error.Conflict("tracking.session_not_live", "Live tracking has not been started for this ride.");
    public static readonly Error NoPositions = Error.Validation("tracking.no_positions", "Send between 1 and 100 positions.");
    public static readonly Error InvalidPosition = Error.Validation("tracking.invalid_position", "Latitude must be -90..90, longitude -180..180, speed 0..400 km/h and heading 0..360.");
    public static readonly Error MessageTooLong = Error.Validation("tracking.message_too_long", "The SOS message can be at most 280 characters.");
    public static readonly Error AlertNotFound = Error.NotFound("tracking.alert_not_found", "SOS alert not found.");
    public static readonly Error CannotAcknowledgeOwnAlert = Error.Conflict("tracking.own_alert", "Another rider must acknowledge your SOS.");
    public static readonly Error NotAllowedToResolve = Error.Forbidden("tracking.cannot_resolve", "Only the rider who raised the SOS or the ride leader can close it.");

    public static Error DependencyUnavailable(string service) =>
        Error.Unavailable("tracking.dependency_unavailable", $"The {service} service is temporarily unavailable. Please try again.");
}
