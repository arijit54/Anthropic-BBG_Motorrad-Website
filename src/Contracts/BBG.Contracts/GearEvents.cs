using BBG.BuildingBlocks.Messaging.Abstractions;

namespace BBG.Contracts.Gear;

// Gear → Notifications: tell a rider what happened to their listing, and that someone is interested.

/// <summary>A captain approved a gear listing: it is public now.</summary>
public sealed record GearListingApproved(Guid ListingId, Guid OwnerId, string Title) : IntegrationEvent;

/// <summary>A captain turned a gear listing down, with a reason the owner can act on.</summary>
public sealed record GearListingRejected(Guid ListingId, Guid OwnerId, string Title, string Reason) : IntegrationEvent;

/// <summary>A rider showed interest in a listing. The owner sees the rider's contact details on the listing page.</summary>
public sealed record GearInterestShown(Guid ListingId, Guid OwnerId, string Title, string InterestedName, string? Message) : IntegrationEvent;
