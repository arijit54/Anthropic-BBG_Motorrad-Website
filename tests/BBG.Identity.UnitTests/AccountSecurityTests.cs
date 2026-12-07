using BBG.Contracts.Identity;
using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Identity.Infrastructure.Security;
using BBG.Testing;

namespace BBG.Identity.UnitTests;

public class AccountSecurityTests
{
    private const string Password = "throttle2026";

    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryAccountTokens _tokens = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly FixedClock _clock = FixedClock.At(2026, 12, 1);
    private readonly PlainHasher _hasher = new();

    private AccountEmails Emails() => Fakes.Emails(_outbox, _tokens);

    private async Task<UserAccount> RegisterAsync(string email = "rider@bbg.example")
    {
        var handler = new RegisterUserHandler(_accounts, new DefaultPasswordPolicy(), _hasher, new AdminForNobody(), new FakeTokens(), Emails(), new CountingUnitOfWork(), _clock);
        var result = await handler.HandleAsync(new RegisterUserCommand(email, "Rider", Password), CancellationToken.None);
        return _accounts.Items.Single(a => a.Id == result.Value.UserId);
    }

    private sealed class AdminForNobody : BBG.Identity.Application.Abstractions.IRoleAssignmentPolicy
    {
        public UserRole RoleFor(EmailAddress email) => UserRole.Member;
    }

    private static string CodeFrom(string url) => Uri.UnescapeDataString(url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..]);

    private string LatestVerifyCode() => CodeFrom(_outbox.Events.OfType<EmailVerificationRequested>().Last().VerifyUrl);
    private string LatestResetCode() => CodeFrom(_outbox.Events.OfType<PasswordResetRequested>().Last().ResetUrl);

    private VerifyEmailHandler Verify() => new(Emails(), _accounts, new CountingUnitOfWork(), _clock);
    private RequestPasswordResetHandler Forgot() => new(Emails(), _accounts, new CountingUnitOfWork(), _clock);
    private ResetPasswordHandler Reset() => new(Emails(), _accounts, new DefaultPasswordPolicy(), _hasher, new FakeTokens(), new CountingUnitOfWork(), _clock);
    private ChangePasswordHandler Change() => new(Emails(), _accounts, new DefaultPasswordPolicy(), _hasher, new CountingUnitOfWork(), _clock);
    private ResendVerificationHandler Resend() => new(Emails(), _accounts, new CountingUnitOfWork(), _clock);

    // ---------- E-mail verification ----------

    [Fact]
    public async Task Signing_up_emails_a_verification_link_and_stores_only_its_hash()
    {
        var account = await RegisterAsync();

        var mail = _outbox.Single<EmailVerificationRequested>();
        Assert.Equal("rider@bbg.example", mail.Email);
        Assert.StartsWith("https://bbg.example/verify-email?token=", mail.VerifyUrl);
        Assert.Equal(_clock.Now.AddHours(24), mail.ExpiresAt);
        Assert.False(account.IsEmailVerified);

        var stored = Assert.Single(_tokens.Items);
        Assert.NotEqual(CodeFrom(mail.VerifyUrl), stored.TokenHash);
        Assert.DoesNotContain(stored.TokenHash, mail.VerifyUrl);
    }

    [Fact]
    public async Task The_verification_link_works_once()
    {
        var account = await RegisterAsync();
        var code = LatestVerifyCode();

        Assert.True((await Verify().HandleAsync(new VerifyEmailCommand(code), CancellationToken.None)).IsSuccess);
        Assert.True(account.IsEmailVerified);
        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, (await Verify().HandleAsync(new VerifyEmailCommand(code), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task The_verification_link_expires_after_a_day()
    {
        var account = await RegisterAsync();
        _clock.Now = _clock.Now.AddHours(25);

        var result = await Verify().HandleAsync(new VerifyEmailCommand(LatestVerifyCode()), CancellationToken.None);

        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, result.Error);
        Assert.False(account.IsEmailVerified);
    }

    [Theory]
    [InlineData("")]
    [InlineData("made-up-code")]
    public async Task A_made_up_code_verifies_nothing(string code)
    {
        await RegisterAsync();
        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, (await Verify().HandleAsync(new VerifyEmailCommand(code), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task Resending_waits_a_minute_and_replaces_the_earlier_link()
    {
        var account = await RegisterAsync();
        var first = LatestVerifyCode();

        Assert.Equal(IdentityErrors.TooSoon, (await Resend().HandleAsync(new ResendVerificationCommand(account.Id), CancellationToken.None)).Error);

        _clock.Now = _clock.Now.AddMinutes(2);
        Assert.True((await Resend().HandleAsync(new ResendVerificationCommand(account.Id), CancellationToken.None)).IsSuccess);
        var second = LatestVerifyCode();

        Assert.NotEqual(first, second);
        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, (await Verify().HandleAsync(new VerifyEmailCommand(first), CancellationToken.None)).Error);
        Assert.True((await Verify().HandleAsync(new VerifyEmailCommand(second), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Resending_to_a_verified_address_sends_nothing()
    {
        var account = await RegisterAsync();
        await Verify().HandleAsync(new VerifyEmailCommand(LatestVerifyCode()), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(5);

        Assert.True((await Resend().HandleAsync(new ResendVerificationCommand(account.Id), CancellationToken.None)).IsSuccess);
        Assert.Single(_outbox.Events.OfType<EmailVerificationRequested>());
    }

    // ---------- Forgotten password ----------

    [Fact]
    public async Task Forgot_password_answers_the_same_for_unknown_addresses_and_sends_nothing()
    {
        await RegisterAsync();

        var result = await Forgot().HandleAsync(new RequestPasswordResetCommand("ghost@bbg.example"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(_outbox.Events.OfType<PasswordResetRequested>());
    }

    [Fact]
    public async Task Forgot_password_emails_a_one_hour_reset_link_at_most_once_a_minute()
    {
        await RegisterAsync();

        await Forgot().HandleAsync(new RequestPasswordResetCommand("RIDER@bbg.example"), CancellationToken.None);
        var again = await Forgot().HandleAsync(new RequestPasswordResetCommand("rider@bbg.example"), CancellationToken.None);

        var mail = _outbox.Single<PasswordResetRequested>();
        Assert.True(again.IsSuccess); // still the same answer
        Assert.StartsWith("https://bbg.example/reset-password?token=", mail.ResetUrl);
        Assert.Equal(_clock.Now.AddHours(1), mail.ExpiresAt);
    }

    [Fact]
    public async Task Resetting_sets_the_new_password_signs_in_verifies_the_address_and_sends_a_notice()
    {
        var account = await RegisterAsync();
        await Forgot().HandleAsync(new RequestPasswordResetCommand("rider@bbg.example"), CancellationToken.None);

        var result = await Reset().HandleAsync(new ResetPasswordCommand(LatestResetCode(), "newroad2027"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(account.Id, result.Value.UserId);
        Assert.True(_hasher.Verify(account.PasswordHash, "newroad2027"));
        Assert.True(account.IsEmailVerified);
        Assert.True(_outbox.Single<PasswordChanged>().ViaResetLink);
    }

    [Fact]
    public async Task A_reset_link_works_once_and_expires_after_an_hour()
    {
        await RegisterAsync();
        await Forgot().HandleAsync(new RequestPasswordResetCommand("rider@bbg.example"), CancellationToken.None);
        var code = LatestResetCode();

        _clock.Now = _clock.Now.AddMinutes(61);
        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, (await Reset().HandleAsync(new ResetPasswordCommand(code, "newroad2027"), CancellationToken.None)).Error);

        await Forgot().HandleAsync(new RequestPasswordResetCommand("rider@bbg.example"), CancellationToken.None);
        var fresh = LatestResetCode();
        Assert.True((await Reset().HandleAsync(new ResetPasswordCommand(fresh, "newroad2027"), CancellationToken.None)).IsSuccess);
        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, (await Reset().HandleAsync(new ResetPasswordCommand(fresh, "another2028"), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_weak_new_password_is_refused_and_the_link_stays_usable()
    {
        var account = await RegisterAsync();
        await Forgot().HandleAsync(new RequestPasswordResetCommand("rider@bbg.example"), CancellationToken.None);
        var code = LatestResetCode();

        Assert.Equal(IdentityErrors.WeakPassword, (await Reset().HandleAsync(new ResetPasswordCommand(code, "short"), CancellationToken.None)).Error);
        Assert.True(_hasher.Verify(account.PasswordHash, Password));
        Assert.True((await Reset().HandleAsync(new ResetPasswordCommand(code, "newroad2027"), CancellationToken.None)).IsSuccess);
    }

    // ---------- Changing the password ----------

    [Fact]
    public async Task Changing_the_password_needs_the_current_one_and_a_different_new_one()
    {
        var account = await RegisterAsync();

        Assert.Equal(IdentityErrors.WrongCurrentPassword, (await Change().HandleAsync(new ChangePasswordCommand(account.Id, "wrong-pass-1", "newroad2027"), CancellationToken.None)).Error);
        Assert.Equal(IdentityErrors.SamePassword, (await Change().HandleAsync(new ChangePasswordCommand(account.Id, Password, Password), CancellationToken.None)).Error);
        Assert.Equal(IdentityErrors.WeakPassword, (await Change().HandleAsync(new ChangePasswordCommand(account.Id, Password, "short"), CancellationToken.None)).Error);
        Assert.Empty(_outbox.Events.OfType<PasswordChanged>());
    }

    [Fact]
    public async Task Changing_the_password_sends_a_notice_and_cancels_outstanding_reset_links()
    {
        var account = await RegisterAsync();
        await Forgot().HandleAsync(new RequestPasswordResetCommand("rider@bbg.example"), CancellationToken.None);
        var pendingReset = LatestResetCode();

        var result = await Change().HandleAsync(new ChangePasswordCommand(account.Id, Password, "newroad2027"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(_hasher.Verify(account.PasswordHash, "newroad2027"));
        Assert.Equal(_clock.Now, account.PasswordChangedAt);
        Assert.False(_outbox.Single<PasswordChanged>().ViaResetLink);
        Assert.Equal(IdentityErrors.InvalidOrExpiredLink, (await Reset().HandleAsync(new ResetPasswordCommand(pendingReset, "another2028"), CancellationToken.None)).Error);
    }

    // ---------- Codes ----------

    [Fact]
    public void Codes_are_unique_url_safe_and_hashed_consistently()
    {
        var generator = new OneTimeCodeGenerator();
        var a = generator.Create();
        var b = generator.Create();

        Assert.NotEqual(a.Code, b.Code);
        Assert.Equal(a.Hash, generator.HashOf(a.Code));
        Assert.Equal(64, a.Hash.Length);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", a.Code);
    }
}
