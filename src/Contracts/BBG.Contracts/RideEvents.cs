using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Rides;

/// <summary>Rides → Notifications: a new ride is open for registration.</summary>
public sealed record RideScheduled(
    Guid RideId, string Title, DateTimeOffset StartsAt, string MeetingPoint, string Destination) : IntegrationEvent;

/// <summary>Rides → Registrations, Notifications: a ride was called off.</summary>
public sealed record RideCancelled(
    Guid RideId, string Title, DateTimeOffset StartsAt, string Reason, IReadOnlyList<Guid> AffectedMemberIds) : IntegrationEvent;

/// <summary>
/// Rides → Registrations, Notifications: a captain changed a ride before it started.
/// <see cref="Changes"/> names what changed ("title", "description", "start_time" (start or end), "capacity", "difficulty", "route", "category").
/// </summary>
public sealed record RideUpdated(
    Guid RideId, string Title, DateTimeOffset StartsAt, string MeetingPoint, string Destination, int DistanceKm,
    IReadOnlyList<string> Changes, IReadOnlyList<Guid> AffectedMemberIds) : IntegrationEvent;

/// <summary>The values <see cref="RideUpdated.Changes"/> can hold.</summary>
public static class RideUpdatedChanges
{
    public const string Title = "title";
    public const string Description = "description";
    public const string StartTime = "start_time";
    public const string Capacity = "capacity";
    public const string Difficulty = "difficulty";
    public const string Route = "route";
    public const string Category = "category";
}
