using BBG.Members.Domain;

namespace BBG.Members.Application.Abstractions;

/// <summary>Write-side persistence for the Member aggregate.</summary>
public interface IMemberRepository
{
    Task<Member?> GetAsync(Guid memberId, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(Guid memberId, CancellationToken cancellationToken);
    Task<bool> HandleTakenAsync(string handle, Guid exceptMemberId, CancellationToken cancellationToken);
    void Add(Member member);
}

/// <summary>The bytes of bikes' photos, kept apart from the members so a profile never loads them.</summary>
public interface IMotorcyclePhotoStore
{
    void Add(IEnumerable<MotorcyclePhoto> photos);

    /// <summary>Marks both sizes of a photo for deletion with the next save.</summary>
    Task RemoveAsync(Guid photoId, CancellationToken cancellationToken);
}

public sealed record MotorcycleDto(
    Guid Id, string Make, string Model, int Year, string? RegistrationNumber, string? Nickname, string? Story,
    Guid? PhotoId, int PhotoWidth, int PhotoHeight);

public sealed record MemberProfileDto(
    Guid Id, string Email, string FullName, string PhoneNumber, string? City, DateTimeOffset JoinedAt, IReadOnlyList<MotorcycleDto> Motorcycles,
    string Handle, string? Bio, int? RidingSince);

/// <summary>Minimal data other services may read over REST (to notify a rider, or check they exist).</summary>
public sealed record MemberContactDto(Guid Id, string FullName, string Email, string PhoneNumber);

/// <summary>A rider on a ride's list, for another service: name, city, handle (for their rider page) and phone.</summary>
public sealed record RosterMemberDto(Guid Id, string FullName, string? City, string Handle, string PhoneNumber);

public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, bool HasMore);

/// <summary>A bike as the public sees it: no registration number.</summary>
public sealed record ShowcaseBikeDto(
    Guid Id, string Make, string Model, int Year, string? Nickname, string? Story, Guid? PhotoId, int PhotoWidth, int PhotoHeight);

/// <summary>A rider in the public directory.</summary>
public sealed record RiderCardDto(
    string Handle, string FullName, string? City, int? RidingSince, string? Bio, int BikeCount, string? LeadBike, Guid? CoverPhotoId,
    DateTimeOffset JoinedAt);

/// <summary>A rider's page, open to anyone. Never their e-mail, phone number or bikes' registration numbers.</summary>
public sealed record RiderProfileDto(
    string Handle, string FullName, string? City, string? Bio, int? RidingSince, DateTimeOffset JoinedAt, IReadOnlyList<ShowcaseBikeDto> Bikes);

/// <summary>One size of a bike's photo (every rider page is public, so are its photos).</summary>
public sealed record PhotoFileDto(byte[] Data, string ContentType);

/// <summary>Read-side queries (projections, no tracking). Segregated from the repository on purpose.</summary>
public interface IMemberReadModel
{
    Task<MemberProfileDto?> GetProfileAsync(Guid memberId, CancellationToken cancellationToken);
    Task<MemberContactDto?> GetContactAsync(Guid memberId, CancellationToken cancellationToken);
    Task<Page<MemberContactDto>> ListContactsAsync(int pageNumber, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<RosterMemberDto>> ListRosterAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);
    Task<Page<RiderCardDto>> ListPublicRidersAsync(string? search, int pageNumber, int pageSize, CancellationToken cancellationToken);
    Task<RiderProfileDto?> GetPublicRiderAsync(string handle, CancellationToken cancellationToken);
    Task<PhotoFileDto?> GetPhotoAsync(Guid photoId, PhotoVariant variant, CancellationToken cancellationToken);
}

/// <summary>Deletes everything this service stores about one member. Safe to repeat.</summary>
public interface IMemberDataEraser
{
    Task EraseAsync(Guid memberId, CancellationToken cancellationToken);
}
