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

/// <summary>Write-side persistence for the bikes' logbooks.</summary>
public interface IBikeLogRepository
{
    Task<BikeLog?> GetAsync(Guid motorcycleId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BikeLog>> ListAsync(Guid memberId, CancellationToken cancellationToken);
    void Add(BikeLog log);
    void Remove(BikeLog log);
}

/// <summary>Write-side persistence for the rides riders recorded.</summary>
public interface IRideLogRepository
{
    Task<RideLog?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> OverlapsAsync(Guid memberId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    void Add(RideLog log);
    void Remove(RideLog log);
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
public sealed record RosterMemberDto(Guid Id, string FullName, string? City, string Handle, string PhoneNumber, bool OnLeaderboard);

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

public sealed record FuelFillDto(
    Guid Id, DateOnly On, int OdometerKm, decimal Litres, decimal? Cost, bool FullTank, bool MissedBefore, decimal? KmPerLitre);

public sealed record BikeReminderDto(
    Guid Id, ReminderKind Kind, string? Label, int? EveryKm, int? EveryMonths, DateOnly? DoneOn, int? DoneKm, DateOnly? ExpiresOn,
    DateOnly? DueOn, int? DueKm, ReminderStage Stage);

public sealed record MonthSpendDto(DateOnly Month, decimal Cost, decimal Litres);

/// <summary>A bike's logbook for its rider: newest fill-ups first, the most urgent reminders first, the last six months of fuel.</summary>
public sealed record BikeLogDto(
    Guid MotorcycleId, int? OdometerKm, DateOnly? OdometerOn, decimal? AverageKmPerLitre, decimal? LastKmPerLitre, decimal? BestKmPerLitre,
    decimal? CostPerKm, IReadOnlyList<MonthSpendDto> Months, IReadOnlyList<FuelFillDto> Fills, IReadOnlyList<BikeReminderDto> Reminders);

/// <summary>A reminder its rider should hear about, for the Notifications service. The id stays the same until the next one falls due.</summary>
public sealed record DueReminderDto(
    Guid NoticeId, Guid MemberId, Guid MotorcycleId, string Bike, ReminderKind Kind, string? Label, ReminderStage Stage,
    DateOnly? DueOn, int? DaysLeft, int? KmLeft);

public sealed record RideLogDto(
    Guid Id, string Name, DateTimeOffset StartedAt, DateTimeOffset EndedAt, decimal Km, int MovingMinutes, int Stops, int ClimbMetres, int? HighestMetres, int NewPlaces);

public sealed record RidingTotalsDto(int Rides, decimal Km, int Days, int ClimbMetres, int NewPlaces, decimal LongestKm, int? HighestMetres);

/// <summary>A rider's own recorded rides, for them only: the latest first, and what they add up to.</summary>
public sealed record RidingDto(bool OnLeaderboard, RidingTotalsDto AllTime, RidingTotalsDto ThisMonth, IReadOnlyList<RideLogDto> Rides);

public enum LeaderboardBy { Km, Days, Climb, Places }

/// <summary>One rider on the leaderboard, best first. Only riders who chose to be on it.</summary>
public sealed record LeaderboardRowDto(string Handle, string FullName, decimal Value, bool Me);

/// <summary>Read-side queries (projections, no tracking). Segregated from the repository on purpose.</summary>
public interface IMemberReadModel
{
    Task<MemberProfileDto?> GetProfileAsync(Guid memberId, CancellationToken cancellationToken);
    Task<MemberContactDto?> GetContactAsync(Guid memberId, CancellationToken cancellationToken);
    Task<Page<MemberContactDto>> ListContactsAsync(int pageNumber, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<RosterMemberDto>> ListRosterAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);
    Task<Page<RiderCardDto>> ListPublicRidersAsync(string? search, int pageNumber, int pageSize, CancellationToken cancellationToken);
    Task<RiderProfileDto?> GetPublicRiderAsync(string handle, CancellationToken cancellationToken);
    Task<RidingDto> GetRidingAsync(Guid memberId, DateOnly monthFrom, CancellationToken cancellationToken);
    /// <param name="from">Rides from this day on; null counts all.</param>
    Task<IReadOnlyList<LeaderboardRowDto>> ListLeaderboardAsync(LeaderboardBy by, DateOnly? from, Guid viewerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<DueReminderDto>> ListDueRemindersAsync(DateOnly today, CancellationToken cancellationToken);
    Task<PhotoFileDto?> GetPhotoAsync(Guid photoId, PhotoVariant variant, CancellationToken cancellationToken);
}

/// <summary>Deletes everything this service stores about one member. Safe to repeat.</summary>
public interface IMemberDataEraser
{
    Task EraseAsync(Guid memberId, CancellationToken cancellationToken);
}
