using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Testing;

namespace BBG.Identity.UnitTests;

public class IdentityTests
{
    private sealed class InMemoryAccounts : IUserAccountRepository
    {
        public List<UserAccount> Items { get; } = [];
        public Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(a => a.Email == email));
        public Task<bool> ExistsAsync(EmailAddress email, CancellationToken ct) => Task.FromResult(Items.Any(a => a.Email == email));
        public void Add(UserAccount account) => Items.Add(account);
    }

    private sealed class PlainHasher : IPasswordHasher
    {
        public string Hash(string password) => "hashed:" + password;
        public bool Verify(string hash, string password) => hash == "hashed:" + password;
    }

    private sealed class FakeTokens : ITokenIssuer
    {
        public AccessToken IssueForUser(UserAccount account) => new($"user-token:{account.Id}", DateTimeOffset.MaxValue);
        public AccessToken IssueForService(string clientId) => new($"service-token:{clientId}", DateTimeOffset.MaxValue);
    }

    private sealed class AdminFor(string email) : IRoleAssignmentPolicy
    {
        public UserRole RoleFor(EmailAddress e) => e.Value == email ? UserRole.Admin : UserRole.Member;
    }

    private readonly InMemoryAccounts _accounts = new();

    private RegisterUserHandler Register() =>
        new(_accounts, new DefaultPasswordPolicy(), new PlainHasher(), new AdminFor("captain@bbg.example"), new FakeTokens(), new CountingUnitOfWork(), FixedClock.At(2026, 1, 1));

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
}
