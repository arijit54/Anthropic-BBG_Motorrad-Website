using BBG.Web.UI.Auth;
using Xunit;

namespace BBG.Web.UI.UnitTests;

public class NewPasswordFormTests
{
    [Theory]
    [InlineData("short1", "short1")]            // too short
    [InlineData("onlylettersss", "onlylettersss")] // no digit
    [InlineData("1234567890", "1234567890")]     // no letter
    public void Passwords_Identity_would_refuse_are_caught_before_sending(string password, string confirm)
    {
        var form = new NewPasswordForm { NewPassword = password, Confirm = confirm };
        Assert.Equal("Use at least 10 characters, with a letter and a digit.", form.Problem());
    }

    [Fact]
    public void The_two_entries_must_match()
    {
        var form = new NewPasswordForm { NewPassword = "backroads2028", Confirm = "backroads2029" };
        Assert.False(form.Matches);
        Assert.Equal("The two new passwords don't match.", form.Problem());
    }

    [Fact]
    public void A_good_matching_password_is_ready_and_clear_wipes_every_field()
    {
        var form = new NewPasswordForm { CurrentPassword = "throttle2026", NewPassword = "backroads2028", Confirm = "backroads2028" };
        Assert.Null(form.Problem());

        form.Clear();
        Assert.Equal(("", "", ""), (form.CurrentPassword, form.NewPassword, form.Confirm));
    }
}
