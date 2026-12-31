using BBG.Members.Application.UseCases;
using BBG.Members.Domain;

namespace BBG.Members.UnitTests;

public class RideLogTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly RideLog.Details Good =
        new("To Taki", Now.AddHours(-4), Now.AddHours(-1), 120.44m, 150, 2, 90, 34, 4);

    private static string? Problem(RideLog.Details d) =>
        RideLog.Create(Guid.NewGuid(), Guid.NewGuid(), d, Now) is { IsFailure: true } r ? r.Error.Code : null;

    [Fact]
    public void A_ride_counts_for_the_day_it_began_in_India()
    {
        var late = Good with { StartedAt = new DateTimeOffset(2027, 1, 9, 19, 0, 0, TimeSpan.Zero), EndedAt = new DateTimeOffset(2027, 1, 9, 22, 0, 0, TimeSpan.Zero) };
        var ride = RideLog.Create(Guid.NewGuid(), Guid.NewGuid(), late, Now).Value;
        Assert.Equal(new DateOnly(2027, 1, 10), ride.RodeOn); // half past midnight there
        Assert.Equal((120.4m, "To Taki"), (ride.Km, ride.Name));
    }

    [Fact]
    public void Numbers_no_ride_can_have_are_refused()
    {
        Assert.Null(Problem(Good));
        Assert.Equal("ridelog.invalid_times", Problem(Good with { EndedAt = Good.StartedAt }));
        Assert.Equal("ridelog.invalid_times", Problem(Good with { EndedAt = Now.AddHours(2) }));
        Assert.Equal("ridelog.invalid_distance", Problem(Good with { Km = 0.3m }));
        Assert.Equal("ridelog.invalid_speed", Problem(Good with { Km = 900 }));
        Assert.Equal("ridelog.invalid_speed", Problem(Good with { MovingMinutes = 400 }));
        Assert.Equal("ridelog.invalid_numbers", Problem(Good with { ClimbMetres = 90_000 }));
        Assert.Equal("ridelog.invalid_numbers", Problem(Good with { HighestMetres = 8_849 }));
        Assert.Equal("ridelog.invalid_numbers", Problem(Good with { NewPlaces = 60 }));
    }

    [Fact]
    public void A_ride_without_a_name_gets_one_and_long_names_are_cut()
    {
        var ride = RideLog.Create(Guid.NewGuid(), Guid.NewGuid(), Good with { Name = "  " }, Now).Value;
        Assert.Equal("Ride", ride.Name);
        ride.Rename(new string('a', 100));
        Assert.Equal(RideLog.MaxNameLength, ride.Name.Length);
    }

    [Theory]
    [InlineData("month", "2027-01-01")]
    [InlineData("year", "2027-01-01")]
    [InlineData("all", null)]
    [InlineData(null, null)]
    public void The_leaderboard_starts_over_every_month_and_year(string? period, string? from) =>
        Assert.Equal(from is null ? null : DateOnly.Parse(from), LeaderboardPeriod.From(period, new DateOnly(2027, 1, 10)));
}
