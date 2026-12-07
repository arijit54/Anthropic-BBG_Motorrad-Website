using BBG.Web.UI.Api;

namespace BBG.Web.UI.UnitTests;

public class RiderHandlesTests
{
    [Theory]
    [InlineData("Asha Rao", "asha-rao")]
    [InlineData("  Dev   Malhotra ", "dev-malhotra")]
    [InlineData("Zoë D'Souza", "zoe-d-souza")]
    [InlineData("Al", "rider")]
    [InlineData("Srinivasaraghavan Venkataramanan Iyer", "srinivasaraghavan-venkataraman")]
    public void Suggests_a_handle_the_server_accepts(string name, string expected) => Assert.Equal(expected, RiderHandles.Suggest(name));
}
