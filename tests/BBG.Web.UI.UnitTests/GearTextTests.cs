using BBG.Web.UI.Api;
using Xunit;

namespace BBG.Web.UI.UnitTests;

public class GearTextTests
{
    [Theory]
    [InlineData(0, "₹0")]
    [InlineData(300, "₹300")]
    [InlineData(4500, "₹4,500")]
    [InlineData(150000, "₹1,50,000")]
    [InlineData(1000000, "₹10,00,000")]
    public void Rupees_use_indian_grouping(int amount, string expected) => Assert.Equal(expected, GearText.Rupees(amount));

    [Fact]
    public void Prices_read_naturally()
    {
        Assert.Equal("₹300/day", GearText.Price(300, null));
        Assert.Equal("₹4,500", GearText.Price(null, 4500));
        Assert.Equal("₹300/day · ₹4,500 to buy", GearText.Price(300, 4500));
    }

    [Fact]
    public void The_form_sends_only_the_prices_that_are_switched_on()
    {
        var form = new GearForm { Title = "Jacket", ForRent = false, ForSale = true, RentPerDay = 300, Deposit = 2000, SalePrice = 4500 };
        var request = form.ToRequest();
        var type = request.GetType();
        Assert.Null(type.GetProperty("RentPerDay")!.GetValue(request));
        Assert.Null(type.GetProperty("Deposit")!.GetValue(request));
        Assert.Equal(4500, type.GetProperty("SalePrice")!.GetValue(request));
    }
}
