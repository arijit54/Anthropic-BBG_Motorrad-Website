using System.Text.RegularExpressions;
using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

/// <summary>
/// A rider's club profile and garage. The id equals the Identity service's account id.
/// A rider may choose to show a public profile: their name, city, bio and bikes, under a handle of their choosing.
/// Contact details and registration numbers are never part of it.
/// </summary>
public sealed partial class Member
{
    public const int MaxMotorcycles = 10;
    public const int MaxBioLength = 600;
    public const int MinHandleLength = 3;
    public const int MaxHandleLength = 30;

    /// <summary>Handles that would read as the club speaking, or clash with the site's own pages.</summary>
    private static readonly HashSet<string> ReservedHandles =
        ["me", "admin", "admins", "captain", "captains", "bbg", "bbgmotorrad", "bbg-motorrad", "club", "official", "support", "help", "new", "edit", "riders"];

    private readonly List<Motorcycle> _motorcycles = [];

    private Member() { } // EF Core

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string? City { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
    public bool IsPublic { get; private set; }
    public string? Handle { get; private set; }
    public string? Bio { get; private set; }
    public int? RidingSince { get; private set; }
    public IReadOnlyCollection<Motorcycle> Motorcycles => _motorcycles.AsReadOnly();

    public static Result<Member> Create(Guid accountId, string email, string fullName, string phoneNumber, string? city, DateTimeOffset now)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("Account id is required.", nameof(accountId));
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("E-mail is required.", nameof(email));

        var member = new Member { Id = accountId, Email = email.Trim().ToLowerInvariant(), JoinedAt = now };
        var update = member.UpdateProfile(fullName, phoneNumber, city);
        return update.IsSuccess ? member : update.Error;
    }

    public Result UpdateProfile(string fullName, string phoneNumber, string? city)
    {
        fullName = fullName?.Trim() ?? string.Empty;
        phoneNumber = phoneNumber?.Trim() ?? string.Empty;
        city = string.IsNullOrWhiteSpace(city) ? null : city.Trim();

        if (fullName.Length is < 2 or > 120) return MemberErrors.InvalidName;
        if (phoneNumber.Length is < 7 or > 20 || !phoneNumber.All(c => char.IsDigit(c) || c is ' ' or '+' or '-')) return MemberErrors.InvalidPhone;
        if (city is { Length: > 80 }) return MemberErrors.InvalidCity;

        FullName = fullName;
        PhoneNumber = phoneNumber;
        City = city;
        return Result.Success();
    }

    /// <summary>
    /// Sets what the public sees. A handle is needed to go public (it is the profile's address) and is kept when
    /// the rider goes private again, so their link works again if they come back. Uniqueness is checked by the caller.
    /// </summary>
    public Result UpdateShowcase(bool isPublic, string? handle, string? bio, int? ridingSince, DateTimeOffset now)
    {
        handle = NormaliseHandle(handle);
        bio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim().Replace("\r\n", "\n");

        if (handle is not null && !IsValidHandle(handle)) return MemberErrors.InvalidHandle;
        if (isPublic && handle is null) return MemberErrors.HandleRequired;
        if (bio is { Length: > MaxBioLength }) return MemberErrors.InvalidBio;
        if (ridingSince is { } since && (since < 1940 || since > now.Year)) return MemberErrors.InvalidRidingSince;

        IsPublic = isPublic;
        Handle = handle;
        Bio = bio;
        RidingSince = ridingSince;
        return Result.Success();
    }

    public static string? NormaliseHandle(string? handle) =>
        string.IsNullOrWhiteSpace(handle) ? null : handle.Trim().TrimStart('@').ToLowerInvariant();

    /// <summary>Lower-case letters, digits and single hyphens between them, e.g. "asha-rao" or "throttle77".</summary>
    public static bool IsValidHandle(string handle) =>
        handle.Length is >= MinHandleLength and <= MaxHandleLength && HandlePattern().IsMatch(handle) && !ReservedHandles.Contains(handle);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex HandlePattern();

    public Result<Motorcycle> AddMotorcycle(
        string make, string model, int year, string? registrationNumber, DateTimeOffset now, string? nickname = null, string? story = null)
    {
        if (_motorcycles.Count >= MaxMotorcycles) return MemberErrors.MotorcycleLimit;
        var details = Motorcycle.Details.Create(make, model, year, registrationNumber, nickname, story, now);
        if (details.IsFailure) return details.Error;

        var motorcycle = new Motorcycle(details.Value);
        _motorcycles.Add(motorcycle);
        return motorcycle;
    }

    public Result UpdateMotorcycle(
        Guid motorcycleId, string make, string model, int year, string? registrationNumber, string? nickname, string? story, DateTimeOffset now)
    {
        var motorcycle = _motorcycles.Find(m => m.Id == motorcycleId);
        if (motorcycle is null) return MemberErrors.MotorcycleNotFound;

        var details = Motorcycle.Details.Create(make, model, year, registrationNumber, nickname, story, now);
        if (details.IsFailure) return details.Error;

        motorcycle.Apply(details.Value);
        return Result.Success();
    }

    /// <summary>Gives a bike its photo. Returns the id of the photo it replaces, if any, so its bytes can be deleted.</summary>
    public Result<Guid?> SetMotorcyclePhoto(Guid motorcycleId, Guid photoId, int width, int height)
    {
        var motorcycle = _motorcycles.Find(m => m.Id == motorcycleId);
        if (motorcycle is null) return MemberErrors.MotorcycleNotFound;
        if (width is < 1 or > MotorcyclePhoto.MaxLargeEdge || height is < 1 or > MotorcyclePhoto.MaxLargeEdge) return MemberErrors.InvalidImageSize;

        var previous = motorcycle.PhotoId;
        motorcycle.SetPhoto(photoId, width, height);
        return previous;
    }

    /// <summary>Takes a bike's photo away. Returns the id of the photo removed, if there was one.</summary>
    public Result<Guid?> RemoveMotorcyclePhoto(Guid motorcycleId)
    {
        var motorcycle = _motorcycles.Find(m => m.Id == motorcycleId);
        if (motorcycle is null) return MemberErrors.MotorcycleNotFound;

        var previous = motorcycle.PhotoId;
        motorcycle.SetPhoto(null, 0, 0);
        return previous;
    }

    public Result RemoveMotorcycle(Guid motorcycleId)
    {
        var motorcycle = _motorcycles.Find(m => m.Id == motorcycleId);
        if (motorcycle is null) return MemberErrors.MotorcycleNotFound;

        _motorcycles.Remove(motorcycle);
        return Result.Success();
    }
}
