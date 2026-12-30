using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Tracking;

/// <summary>
/// Tracking → Notifications: a rider pressed SOS. Recipients are the ride leader and every other
/// confirmed rider. Location is null when the phone had no GPS fix.
/// </summary>
public sealed record SosRaised(
    Guid AlertId, Guid RideId, string RideTitle, Guid MemberId, string MemberName,
    double? Latitude, double? Longitude, string? Message, DateTimeOffset RaisedAt,
    IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;

/// <summary>Tracking → Notifications: the first rider said they are responding to an SOS, so phones can stop ringing.</summary>
public sealed record SosAcknowledged(
    Guid AlertId, Guid RideId, string RideTitle, Guid MemberId, string MemberName,
    string AcknowledgedByName, IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;

/// <summary>Tracking → Notifications: an SOS was closed (rider safe, or resolved by the leader).</summary>
public sealed record SosResolved(
    Guid AlertId, Guid RideId, string RideTitle, Guid MemberId, string MemberName,
    string ResolvedByName, bool ResolvedByRider, IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;
