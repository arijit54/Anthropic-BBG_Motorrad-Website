using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

/// <summary>A rider's club profile and garage. The id equals the Identity service's account id.</summary>
public sealed class Member
{
    public const int MaxMotorcycles = 10;

    private readonly List<Motorcycle> _motorcycles = [];

    private Member() { } // EF Core

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string? City { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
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

    public Result<Motorcycle> AddMotorcycle(string make, string model, int year, string? registrationNumber, DateTimeOffset now)
    {
        make = make?.Trim() ?? string.Empty;
        model = model?.Trim() ?? string.Empty;
        registrationNumber = string.IsNullOrWhiteSpace(registrationNumber) ? null : registrationNumber.Trim().ToUpperInvariant();

        if (make.Length is 0 or > 60 || model.Length is 0 or > 60) return MemberErrors.InvalidMotorcycle;
        if (year < 1900 || year > now.Year + 1) return MemberErrors.InvalidModelYear;
        if (_motorcycles.Count >= MaxMotorcycles) return MemberErrors.MotorcycleLimit;

        var motorcycle = new Motorcycle(make, model, year, registrationNumber);
        _motorcycles.Add(motorcycle);
        return motorcycle;
    }

    public Result RemoveMotorcycle(Guid motorcycleId)
    {
        var motorcycle = _motorcycles.Find(m => m.Id == motorcycleId);
        if (motorcycle is null) return MemberErrors.MotorcycleNotFound;

        _motorcycles.Remove(motorcycle);
        return Result.Success();
    }
}
