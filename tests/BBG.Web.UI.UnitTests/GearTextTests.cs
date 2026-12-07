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

    [Theory]
    [InlineData("98300 12345", "https://wa.me/919830012345")]
    [InlineData("+91 98300-12345", "https://wa.me/919830012345")]
    [InlineData("098300 12345", "https://wa.me/919830012345")]
    [InlineData("+44 7700 900123", "https://wa.me/447700900123")]
    public void WhatsApp_links_carry_a_country_code(string phone, string expected) =>
        Assert.StartsWith(expected + "?text=", GearText.WhatsAppLink(phone, "Jacket"));

    [Fact]
    public void Tel_links_keep_digits_and_the_leading_plus() => Assert.Equal("+919830012345", GearText.TelNumber("+91 98300-12345"));
}
