using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Registrations;

/// <summary>Registrations → Rides: a member asked for a seat. Rides owns capacity and decides.</summary>
public sealed record RideRegistrationSubmitted(Guid RegistrationId, Guid RideId, Guid MemberId) : IntegrationEvent;

/// <summary>Rides → Registrations, Notifications: a seat was reserved.</summary>
public sealed record RideRegistrationConfirmed(
    Guid RegistrationId, Guid RideId, Guid MemberId, string RideTitle, DateTimeOffset RideStartsAt) : IntegrationEvent;

/// <summary>Rides → Registrations, Notifications: no seat could be reserved.</summary>
public sealed record RideRegistrationRejected(
    Guid RegistrationId, Guid RideId, Guid MemberId, string RideTitle, string Reason) : IntegrationEvent;

/// <summary>Registrations → Rides: the member withdrew; release the seat.</summary>
public sealed record RideRegistrationCancelled(Guid RegistrationId, Guid RideId, Guid MemberId) : IntegrationEvent;
