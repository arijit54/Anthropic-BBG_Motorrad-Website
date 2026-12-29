using BBG.Identity.Domain;
using BBG.Identity.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace BBG.Identity.UnitTests;

public class AdminEmailsTests
{
    private static UserRole RoleFor(string email, params string[] adminEmails) =>
        new ConfiguredRoleAssignmentPolicy(Options.Create(new BootstrapOptions { AdminEmails = [.. adminEmails] }))
            .RoleFor(EmailAddress.Create(email).Value);

    [Theory]
    [InlineData("one@example.com")]
    [InlineData("two@example.com")]
    [InlineData("three@example.com")]
    [InlineData("four@example.com")]
    public void Admins_can_share_one_entry_or_have_their_own(string email) =>
        Assert.Equal(UserRole.Admin, RoleFor(email, "one@example.com, Two@Example.com;three@example.com,", "four@example.com"));

    [Theory]
    [InlineData("someone@example.com")]
    [InlineData("ne@example.com")]
    public void Everyone_else_is_a_member(string email) =>
        Assert.Equal(UserRole.Member, RoleFor(email, "one@example.com,two@example.com", ""));
}
