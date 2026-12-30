using System.Net;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Identity.Infrastructure.Erasure;
using BBG.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.Identity.UnitTests;

public class DeleteAccountTests
{
    private const string Password = "throttle2026";

    private sealed class RecordingErasure(Result outcome) : IMemberDataErasure
    {
        public List<Guid> Erased { get; } = [];
        public Task<Result> EraseEverywhereAsync(Guid memberId, CancellationToken ct)
        {
            Erased.Add(memberId);
            return Task.FromResult(outcome);
        }
    }

    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryAccountTokens _tokens = new();
    private readonly FixedClock _clock = FixedClock.At(2026, 12, 1);

    private UserAccount Account()
    {
        var account = UserAccount.Create(EmailAddress.Create("asha@bbg.example").Value, "Asha", "hashed:" + Password, UserRole.Member, _clock.Now).Value;
        _accounts.Add(account);
        _tokens.Add(AccountToken.Issue(account.Id, AccountTokenPurpose.VerifyEmail, "hash", _clock.Now));
        return account;
    }

    private static DeleteAccountHandler Handler(InMemoryAccounts accounts, InMemoryAccountTokens tokens, IMemberDataErasure erasure) =>
        new(accounts, new PlainHasher(), new AccountEraser(accounts, tokens, erasure, new CountingUnitOfWork()));

    [Fact]
    public async Task Erases_the_rider_everywhere_then_the_login()
    {
        var account = Account();
        var erasure = new RecordingErasure(Result.Success());

        var result = await Handler(_accounts, _tokens, erasure).HandleAsync(new DeleteAccountCommand(account.Id, Password), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal([account.Id], erasure.Erased);
        Assert.Empty(_accounts.Items);
        Assert.Empty(_tokens.Items);
    }

    [Fact]
    public async Task Needs_the_password_and_erases_nothing_without_it()
    {
        var account = Account();
        var erasure = new RecordingErasure(Result.Success());

        var result = await Handler(_accounts, _tokens, erasure).HandleAsync(new DeleteAccountCommand(account.Id, "guess1234567"), CancellationToken.None);

        Assert.Equal(IdentityErrors.WrongPassword, result.Error);
        Assert.Empty(erasure.Erased);
        Assert.Single(_accounts.Items);
    }

    [Fact]
    public async Task Keeps_the_login_when_a_service_could_not_erase_so_the_rider_can_try_again()
    {
        var account = Account();
        var result = await Handler(_accounts, _tokens, new RecordingErasure(IdentityErrors.ErasureIncomplete))
            .HandleAsync(new DeleteAccountCommand(account.Id, Password), CancellationToken.None);

        Assert.Equal(IdentityErrors.ErasureIncomplete, result.Error);
        Assert.Single(_accounts.Items);
    }

    private sealed class FakeServices(Func<HttpRequestMessage, HttpStatusCode> answer) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];
        public IEnumerable<string> Erasures => Calls.Where(c => c.StartsWith("DELETE", StringComparison.Ordinal));
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add($"{request.Method} {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(answer(request)));
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri($"http://{name.ToLowerInvariant()}/") };
    }

    [Fact]
    public async Task Every_service_is_asked_to_erase_with_members_last()
    {
        var id = Guid.NewGuid();
        var services = new FakeServices(_ => HttpStatusCode.NoContent);

        var result = await new ServiceDataErasure(new Clients(services), NullLogger<ServiceDataErasure>.Instance).EraseEverywhereAsync(id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
        [
            $"DELETE http://registrations/internal/registrations/members/{id}",
            $"DELETE http://gear/internal/gear/members/{id}",
            $"DELETE http://community/internal/community/members/{id}",
            $"DELETE http://tracking/internal/tracking/members/{id}",
            $"DELETE http://notifications/internal/notifications/members/{id}",
            $"DELETE http://members/internal/members/{id}"
        ], services.Erasures);
        Assert.Equal(6, services.Calls.TakeWhile(c => c.StartsWith("GET", StringComparison.Ordinal)).Count()); // all woken first
    }

    [Fact]
    public async Task Stops_at_the_first_service_that_fails()
    {
        var services = new FakeServices(r => r.RequestUri!.Host == "gear" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NoContent);

        var result = await new ServiceDataErasure(new Clients(services), NullLogger<ServiceDataErasure>.Instance).EraseEverywhereAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(IdentityErrors.ErasureIncomplete, result.Error);
        Assert.Equal(2, services.Erasures.Count());
    }
}
