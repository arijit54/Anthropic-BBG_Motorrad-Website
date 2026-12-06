using BBG.BuildingBlocks.Common.Results;

namespace BBG.Rides.Domain;

public static class RideErrors
{
    public static readonly Error NotFound = Error.NotFound("rides.not_found", "Ride not found.");
    public static readonly Error InvalidTitle = Error.Validation("rides.invalid_title", "Title must be 3-120 characters.");
    public static readonly Error InvalidLocation = Error.Validation("rides.invalid_location", "Meeting point and destination are required (max 200 characters).");
    public static readonly Error InvalidDescription = Error.Validation("rides.invalid_description", "Description must be at most 4000 characters.");
    public static readonly Error StartInPast = Error.Validation("rides.start_in_past", "A ride must start in the future.");
    public static readonly Error InvalidCapacity = Error.Validation("rides.invalid_capacity", $"Capacity must be between 1 and {Ride.MaxCapacity}.");
    public static readonly Error InvalidDistance = Error.Validation("rides.invalid_distance", "Distance must be between 1 and 5000 km.");
    public static readonly Error Full = Error.Conflict("rides.full", "The ride is full.");
    public static readonly Error Cancelled = Error.Conflict("rides.cancelled", "The ride has been cancelled.");
    public static readonly Error AlreadyStarted = Error.Conflict("rides.already_started", "The ride has already started.");
    public static readonly Error AlreadyRegistered = Error.Conflict("rides.already_registered", "The member already holds a seat on this ride.");
    public static readonly Error CancellationReasonRequired = Error.Validation("rides.cancellation_reason_required", "A reason is required to cancel a ride.");
}
