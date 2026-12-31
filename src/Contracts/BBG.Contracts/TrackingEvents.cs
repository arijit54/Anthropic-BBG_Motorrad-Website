using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Tracking;

/// <summary>
/// Tracking → Notifications: a rider pressed SOS. Recipients are the ride leader and every other
/// confirmed rider. Location is null when the phone had no GPS fix; PressedAt is set when the phone had
/// no signal at the time and the SOS arrived late.
/// </summary>
public sealed record SosRaised(
    Guid AlertId, Guid RideId, string RideTitle, Guid MemberId, string MemberName,
    double? Latitude, double? Longitude, string? Message, DateTimeOffset RaisedAt,
    IReadOnlyList<Guid> RecipientIds, DateTimeOffset? PressedAt = null) : IntegrationEvent;

/// <summary>Tracking → Notifications: the first rider said they are responding to an SOS, so phones can stop ringing.</summary>
public sealed record SosAcknowledged(
    Guid AlertId, Guid RideId, string RideTitle, Guid MemberId, string MemberName,
    string AcknowledgedByName, IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;

/// <summary>Tracking → Notifications: an SOS was closed (rider safe, or resolved by the leader).</summary>
public sealed record SosResolved(
    Guid AlertId, Guid RideId, string RideTitle, Guid MemberId, string MemberName,
    string ResolvedByName, bool ResolvedByRider, IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;

/// <summary>A rider whose phone has gone silent, and where it last was.</summary>
public sealed record OverdueRider(Guid MemberId, string Name, DateTimeOffset LastHeardAt, double Latitude, double Longitude);

/// <summary>Tracking → Notifications: riders on a live ride have not been heard from for a while. Recipients: the leader, or everyone else when the leader is one of them.</summary>
public sealed record RidersOverdue(
    Guid RideId, string RideTitle, DateTimeOffset At, IReadOnlyList<OverdueRider> Riders, IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;

/// <summary>Tracking → Notifications: a rider reported as silent is heard from again.</summary>
public sealed record RiderBackInContact(
    Guid RideId, string RideTitle, Guid MemberId, string MemberName, IReadOnlyList<Guid> RecipientIds) : IntegrationEvent;
