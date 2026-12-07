using BBG.Web.UI;
using Xunit;

namespace BBG.Web.UI.UnitTests;

public class ClubInfoTests
{
    [Theory]
    [InlineData("+91 98300 12345", "https://wa.me/919830012345")]
    [InlineData("919830012345", "https://wa.me/919830012345")]
    [InlineData("+91-98300-12345", "https://wa.me/919830012345")]
    [InlineData("https://chat.whatsapp.com/AbCdEf", "https://chat.whatsapp.com/AbCdEf")]
    [InlineData("https://wa.me/919830012345", "https://wa.me/919830012345")]
    public void A_number_or_a_link_opens_the_club_chat(string configured, string expected) =>
        Assert.Equal(expected, new ClubInfo { WhatsApp = configured }.WhatsAppLink());

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("12345")]
    public void Nothing_usable_shows_no_whatsapp(string? configured)
    {
        var club = new ClubInfo { WhatsApp = configured };
        Assert.Null(club.WhatsAppLink());
        Assert.False(club.HasSocials);
    }

    [Fact]
    public void A_topic_arrives_already_typed() =>
        Assert.Equal("https://wa.me/919830012345?text=Hi%20BBG%21%20I%27d%20like%20to%20join.",
            new ClubInfo { WhatsApp = "+91 98300 12345" }.WhatsAppLink("Hi BBG! I'd like to join."));
}
