using BBG.Web.UI.Api;

namespace BBG.Web.UI.UnitTests;

public sealed class BikeTextTests
{
    private static readonly DateOnly Today = new(2027, 1, 10);

    private static BikeReminder R(string kind, int? dueKm = null, DateOnly? dueOn = null, int? everyKm = null, int? months = null) =>
        new(Guid.NewGuid(), kind, null, everyKm, months, null, null, null, dueOn, dueKm, "Fine");

    [Fact]
    public void Numbers_read_the_indian_way()
    {
        Assert.Equal(["999 km", "12,450 km", "1,25,000 km"], new[] { 999, 12_450, 125_000 }.Select(BikeText.Km));
        Assert.Equal("₹1,030", BikeText.Rupees(1029.6m));
    }

    [Fact]
    public void A_reminder_says_when()
    {
        Assert.Equal("In 230 km or by 4 Mar 2027", BikeText.When(R("EngineOil", 5_230, new(2027, 3, 4)), 5_000, Today));
        Assert.Equal("40 km over", BikeText.When(R("ChainLube", 5_000), 5_040, Today));
        Assert.Equal("Due now", BikeText.When(R("ChainLube", 5_000), 5_000, Today));
        Assert.Equal("Since 9 Jan 2027", BikeText.When(R("Service", dueOn: new(2027, 1, 9)), null, Today));
        Assert.Equal("Expires in 12 days, on 22 Jan 2027", BikeText.When(R("Insurance", dueOn: new(2027, 1, 22)), null, Today));
        Assert.Equal("Every 5,000 km or 6 months", BikeText.Every(R("EngineOil", everyKm: 5000, months: 6)));
    }
}
