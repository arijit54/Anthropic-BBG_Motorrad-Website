using BBG.BuildingBlocks.Common.Results;

namespace BBG.Gear.Domain;

/// <summary>
/// A rider would like to rent or buy a listed item. The owner sees the rider's name, message and phone number
/// (taken from their rider profile when they showed interest) and gets in touch; the owner's number is never shown.
/// </summary>
public sealed class GearInterest
{
    public const int MaxMessageLength = 300;

    private GearInterest() { } // EF Core

    public Guid Id { get; private set; }
    public Guid ListingId { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberName { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string? Message { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<GearInterest> Show(GearListing listing, Guid memberId, RiderContact contact, string? message, DateTimeOffset now)
    {
        if (!listing.IsPublic) return GearErrors.NotOpenForInterest;
        if (listing.OwnerId == memberId) return GearErrors.OwnListing;
        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > MaxMessageLength }) return GearErrors.InvalidMessage;
        if (string.IsNullOrWhiteSpace(contact.PhoneNumber)) return GearErrors.ProfileRequired;

        return new GearInterest
        {
            Id = Guid.NewGuid(),
            ListingId = listing.Id,
            MemberId = memberId,
            MemberName = GearListing.CleanName(contact.Name),
            PhoneNumber = contact.PhoneNumber.Trim(),
            Message = message,
            CreatedAt = now
        };
    }

    /// <summary>Showing interest again updates the message (and the number, if it changed) rather than adding a second one.</summary>
    public Result Update(RiderContact contact, string? message, DateTimeOffset now)
    {
        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > MaxMessageLength }) return GearErrors.InvalidMessage;
        if (string.IsNullOrWhiteSpace(contact.PhoneNumber)) return GearErrors.ProfileRequired;
        MemberName = GearListing.CleanName(contact.Name);
        PhoneNumber = contact.PhoneNumber.Trim();
        Message = message;
        CreatedAt = now;
        return Result.Success();
    }
}

/// <summary>How the owner can reach an interested rider, from the rider's profile in the Members service.</summary>
public sealed record RiderContact(string Name, string PhoneNumber);
