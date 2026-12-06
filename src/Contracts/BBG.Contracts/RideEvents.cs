using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Rides;

/// <summary>Rides → Notifications: a new ride is open for registration.</summary>
public sealed record RideScheduled(
    Guid RideId, string Title, DateTimeOffset StartsAt, string MeetingPoint, string Destination) : IntegrationEvent;

/// <summary>Rides → Registrations, Notifications: a ride was called off.</summary>
public sealed record RideCancelled(
    Guid RideId, string Title, DateTimeOffset StartsAt, string Reason, IReadOnlyList<Guid> AffectedMemberIds) : IntegrationEvent;
