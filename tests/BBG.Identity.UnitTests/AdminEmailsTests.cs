using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Identity.Infrastructure.Security;
using BBG.Testing;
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

    [Fact]
    public async Task Riders_listed_after_they_signed_up_become_captains_and_nobody_is_demoted()
    {
        var accounts = new InMemoryAccounts();
        UserAccount Add(string email, UserRole role)
        {
            var account = UserAccount.Create(EmailAddress.Create(email).Value, email, "hash", role, DateTimeOffset.UnixEpoch).Value;
            accounts.Add(account);
            return account;
        }
        var listed = Add("listed@example.com", UserRole.Member);
        var other = Add("other@example.com", UserRole.Member);
        var formerlyListed = Add("former@example.com", UserRole.Admin);
        var list = new ConfiguredRoleAssignmentPolicy(Options.Create(new BootstrapOptions { AdminEmails = ["new@example.com,\nListed@Example.com, not-an-email"] }));
        var saves = new CountingUnitOfWork();
        var handler = new PromoteCaptainsHandler(accounts, list, saves);

        Assert.Equal(1, (await handler.HandleAsync(new PromoteCaptainsCommand(), CancellationToken.None)).Value);
        Assert.Equal((UserRole.Admin, UserRole.Member, UserRole.Admin), (listed.Role, other.Role, formerlyListed.Role));
        Assert.Equal(0, (await handler.HandleAsync(new PromoteCaptainsCommand(), CancellationToken.None)).Value); // nothing left to do
    }
}
