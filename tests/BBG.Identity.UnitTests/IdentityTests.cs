using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Testing;

namespace BBG.Identity.UnitTests;

public class IdentityTests
{
    private sealed class AdminFor(string email) : IRoleAssignmentPolicy
    {
        public UserRole RoleFor(EmailAddress e) => e.Value == email ? UserRole.Admin : UserRole.Member;
    }

    private readonly InMemoryAccounts _accounts = new();

    private RegisterUserHandler Register() =>
        new(_accounts, new DefaultPasswordPolicy(), new PlainHasher(), new AdminFor("captain@bbg.example"), new FakeTokens(), Fakes.Emails(new RecordingOutbox()), new CountingUnitOfWork(), FixedClock.At(2026, 1, 1));

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    [InlineData("a@b@c.com")]
    public void EmailAddress_rejects_invalid_values(string raw) => Assert.True(EmailAddress.Create(raw).IsFailure);

    [Fact]
    public void EmailAddress_is_normalised() => Assert.Equal("rider@bbg.example", EmailAddress.Create("  Rider@BBG.example ").Value.Value);

    [Theory]
    [InlineData("short1")]
    [InlineData("onlyletterslong")]
    [InlineData("1234567890")]
    public async Task Register_enforces_the_password_policy(string password)
    {
        var result = await Register().HandleAsync(new RegisterUserCommand("rider@bbg.example", "Rider", password), CancellationToken.None);
        Assert.Equal(IdentityErrors.WeakPassword, result.Error);
    }

    [Fact]
    public async Task Register_rejects_a_duplicate_email_case_insensitively()
    {
        await Register().HandleAsync(new RegisterUserCommand("rider@bbg.example", "Rider", "throttle2026"), CancellationToken.None);
        var second = await Register().HandleAsync(new RegisterUserCommand("RIDER@bbg.example", "Rider 2", "throttle2026"), CancellationToken.None);
        Assert.Equal(IdentityErrors.EmailTaken, second.Error);
    }

    [Fact]
    public async Task Register_assigns_roles_through_the_policy_and_never_stores_the_plain_password()
    {
        var result = await Register().HandleAsync(new RegisterUserCommand("captain@bbg.example", "Captain", "throttle2026"), CancellationToken.None);

        Assert.Equal("admin", result.Value.Role);
        Assert.NotEqual("throttle2026", _accounts.Items.Single().PasswordHash);
    }

    [Fact]
    public async Task Login_does_not_reveal_whether_the_email_exists()
    {
        await Register().HandleAsync(new RegisterUserCommand("rider@bbg.example", "Rider", "throttle2026"), CancellationToken.None);
        var login = new LoginHandler(_accounts, new PlainHasher(), new FakeTokens());

        var wrongPassword = await login.HandleAsync(new LoginCommand("rider@bbg.example", "wrong-pass-1"), CancellationToken.None);
        var unknownUser = await login.HandleAsync(new LoginCommand("ghost@bbg.example", "throttle2026"), CancellationToken.None);
        var ok = await login.HandleAsync(new LoginCommand("rider@bbg.example", "throttle2026"), CancellationToken.None);

        Assert.Equal(IdentityErrors.InvalidCredentials, wrongPassword.Error);
        Assert.Equal(IdentityErrors.InvalidCredentials, unknownUser.Error);
        Assert.True(ok.IsSuccess);
    }

    [Fact]
    public async Task A_session_is_prolonged_for_a_day_but_not_past_a_password_change()
    {
        var clock = FixedClock.At(2026, 1, 2);
        var email = EmailAddress.Create("rider@bbg.example").Value;
        var account = UserAccount.Create(email, "Rider", "hash", UserRole.Member, clock.Now.AddDays(-9)).Value;
        _accounts.Add(account);
        var handler = new RenewSessionHandler(_accounts, new FakeTokens(), clock);
        Task<BBG.BuildingBlocks.Common.Results.Result<AuthResult>> Renew(double hoursAgo) =>
            handler.HandleAsync(new RenewSessionCommand(account.Id, clock.Now.AddHours(-hoursAgo)), default);

        Assert.True((await Renew(20)).IsSuccess);
        Assert.Equal(IdentityErrors.SessionTooOld, (await Renew(25)).Error);

        account.ChangePasswordHash("other", clock.Now.AddHours(-1));
        Assert.Equal(IdentityErrors.SessionTooOld, (await Renew(20)).Error);
        Assert.True((await Renew(0.5)).IsSuccess);
        Assert.Equal(IdentityErrors.AccountNotFound, (await handler.HandleAsync(new RenewSessionCommand(Guid.NewGuid(), clock.Now), default)).Error);
    }
}
