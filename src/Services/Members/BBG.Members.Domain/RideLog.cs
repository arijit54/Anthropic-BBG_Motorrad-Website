using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

/// <summary>
/// One ride a rider recorded with their phone, as numbers only: where they rode, their top speed and their g-force never
/// leave the phone. The id is made there, so sending a ride twice changes nothing.
/// </summary>
public sealed class RideLog
{
    public const int MaxNameLength = 60;
    private const int FastestAverageKmh = 160;
    private const int HighestRoadMetres = 6_500;
    private static readonly TimeSpan Longest = TimeSpan.FromHours(48);
    private static readonly TimeSpan ClubTime = new(5, 30, 0);

    private RideLog() { } // EF Core

    public Guid Id { get; private set; }
    public Guid MemberId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset EndedAt { get; private set; }

    /// <summary>The day it began in India, where the club rides: what "riding days" and the months of the leaderboard go by.</summary>
    public DateOnly RodeOn { get; private set; }
    public decimal Km { get; private set; }
    public int MovingMinutes { get; private set; }
    public int Stops { get; private set; }
    public int ClimbMetres { get; private set; }
    public int? HighestMetres { get; private set; }

    /// <summary>Areas of about 10 by 10 km the rider had not recorded a ride in before. Counted by the phone.</summary>
    public int NewPlaces { get; private set; }

    /// <summary>What the phone sends.</summary>
    public sealed record Details(
        string? Name, DateTimeOffset StartedAt, DateTimeOffset EndedAt, decimal Km, int MovingMinutes, int Stops, int ClimbMetres, int? HighestMetres, int NewPlaces);

    /// <summary>The checks keep GPS faults and made-up rides off the leaderboard.</summary>
    public static Result<RideLog> Create(Guid id, Guid memberId, Details d, DateTimeOffset now)
    {
        var lasted = d.EndedAt - d.StartedAt;
        if (id == Guid.Empty || lasted <= TimeSpan.Zero || lasted > Longest || d.StartedAt.Year < 2026 || d.EndedAt > now.AddMinutes(10)) return RideLogErrors.InvalidTimes;
        if (d.Km is < 0.5m or > 3_000) return RideLogErrors.InvalidDistance;
        if (d.MovingMinutes < 1 || d.MovingMinutes > lasted.TotalMinutes + 1 || d.Km > (d.MovingMinutes + 1) * FastestAverageKmh / 60m) return RideLogErrors.InvalidSpeed;
        if (d.Stops is < 0 or > 500 || d.NewPlaces < 0 || d.NewPlaces > d.Km / 3 + 2) return RideLogErrors.InvalidNumbers;
        // The steepest roads climb about 100 m in a km.
        if (d.ClimbMetres < 0 || d.ClimbMetres > d.Km * 120 + 100 || d.HighestMetres is < -100 or > HighestRoadMetres) return RideLogErrors.InvalidNumbers;

        var log = new RideLog
        {
            Id = id, MemberId = memberId, StartedAt = d.StartedAt.ToUniversalTime(), EndedAt = d.EndedAt.ToUniversalTime(),
            RodeOn = DateOnly.FromDateTime(d.StartedAt.ToOffset(ClubTime).DateTime),
            Km = decimal.Round(d.Km, 1), MovingMinutes = d.MovingMinutes, Stops = d.Stops, ClimbMetres = d.ClimbMetres,
            HighestMetres = d.HighestMetres, NewPlaces = d.NewPlaces
        };
        log.Rename(d.Name);
        return log;
    }

    public void Rename(string? name)
    {
        name = name?.Trim() ?? string.Empty;
        Name = name.Length == 0 ? "Ride" : name.Length > MaxNameLength ? name[..MaxNameLength] : name;
    }
}

public static class RideLogErrors
{
    public static readonly Error InvalidTimes = Error.Validation("ridelog.invalid_times", "This ride's times don't look right, so it isn't counted.");
    public static readonly Error InvalidDistance = Error.Validation("ridelog.invalid_distance", "Rides from 500 m to 3,000 km are counted.");
    public static readonly Error InvalidSpeed = Error.Validation("ridelog.invalid_speed", "This ride's distance doesn't fit its riding time, so it isn't counted.");
    public static readonly Error InvalidNumbers = Error.Validation("ridelog.invalid_numbers", "This ride's numbers don't look right, so it isn't counted.");
    public static readonly Error Overlaps = Error.Validation("ridelog.overlaps", "Another of your rides covers the same time, so this one isn't counted.");
}
