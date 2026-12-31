using BBG.BuildingBlocks.Common.Results;

namespace BBG.Rides.Domain;

public static class RideErrors
{
    public static readonly Error NotFound = Error.NotFound("rides.not_found", "Ride not found.");
    public static readonly Error NoClimb = Error.NotFound("rides.no_climb", "The hills on this ride aren't known.");
    public static readonly Error InvalidTitle = Error.Validation("rides.invalid_title", "Title must be 3-120 characters.");
    public static readonly Error InvalidStopCount = Error.Validation("rides.invalid_stop_count", "A route needs a start and a finish.");
    public static readonly Error InvalidStopName = Error.Validation("rides.invalid_stop_name", $"Every stop needs a name of at most {RouteStop.MaxNameLength} characters.");
    public static readonly Error InvalidStopPosition = Error.Validation("rides.invalid_stop_position", "A stop's position is not on the map.");
    public static readonly Error InvalidStopKind = Error.Validation("rides.invalid_stop_kind", "Choose what happens at the stop: fuel, food, a break, a viewpoint, a regroup or the night's stay.");
    public static readonly Error InvalidRoute = Error.Validation("rides.invalid_route", "The route could not be read.");
    public static readonly Error InvalidDescription = Error.Validation("rides.invalid_description", "Description must be at most 4000 characters.");
    public static readonly Error StartInPast = Error.Validation("rides.start_in_past", "A ride must start in the future.");
    public static readonly Error InvalidCapacity = Error.Validation("rides.invalid_capacity", $"Capacity must be between 1 and {Ride.MaxCapacity}.");
    public static readonly Error InvalidCategory = Error.Validation("rides.invalid_category", "Choose a day ride, a weekend ride or an expedition.");
    public static readonly Error EndRequired = Error.Validation("rides.end_required", "Weekend rides and expeditions need the date riders are back.");
    public static readonly Error InvalidEnd = Error.Validation("rides.invalid_end", $"A ride must end after it starts, and within {Ride.MaxDays} days.");
    public static readonly Error InvalidDistance = Error.Validation("rides.invalid_distance", "The route must be at least 1 km long.");
    public static readonly Error Full = Error.Conflict("rides.full", "The ride is full.");
    public static readonly Error WaitlistFull = Error.Conflict("rides.waitlist_full", $"The ride is full and so is its waitlist ({Ride.MaxWaitlist} riders).");
    public static readonly Error Cancelled = Error.Conflict("rides.cancelled", "The ride has been cancelled.");
    public static readonly Error AlreadyStarted = Error.Conflict("rides.already_started", "The ride has already started.");
    public static readonly Error AlreadyRegistered = Error.Conflict("rides.already_registered", "The member already holds a seat on this ride, or is waiting for one.");
    public static Error CapacityBelowReserved(int reserved) =>
        Error.Validation("rides.capacity_below_reserved", $"{reserved} riders already hold seats, so the capacity can't be lower than {reserved}.");
    public static readonly Error PosterNotFound = Error.NotFound("rides.poster_not_found", "Poster not found.");
    public static readonly Error PosterMissing = Error.Validation("rides.poster_missing", "Choose a poster to upload.");
    public static readonly Error UnsupportedPoster = Error.Validation("rides.unsupported_poster", "Posters must be JPEG, PNG or WebP.");
    public static readonly Error InvalidPosterSize = Error.Validation("rides.invalid_poster_size", "The poster's size is out of range.");
    public static Error PosterTooLarge(int maxBytes) => Error.Validation("rides.poster_too_large", $"The poster must be at most {maxBytes / 1024} KB.");
    public static readonly Error CancellationReasonRequired = Error.Validation("rides.cancellation_reason_required", "A reason is required to cancel a ride.");
}
