using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;
using BBG.Identity.Domain;
using BBG.Testing;

namespace BBG.Identity.UnitTests;

public class ManageRidersTests
{
    private const string Password = "throttle2026";

    private sealed class RecordingErasure : IMemberDataErasure
    {
        public Result Outcome { get; set; } = Result.Success();
        public List<Guid> Erased { get; } = [];
        public Task<Result> EraseEverywhereAsync(Guid memberId, CancellationToken ct)
        {
            Erased.Add(memberId);
            return Task.FromResult(Outcome);
        }
    }

    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryAccountTokens _tokens = new();
    private readonly RecordingErasure _erasure = new();
    private readonly UserAccount _captain, _rider;

    public ManageRidersTests()
    {
        _captain = Add("Captain", UserRole.Admin);
        _rider = Add("Rider", UserRole.Member);
    }

    private UserAccount Add(string name, UserRole role)
    {
        var account = UserAccount.Create(EmailAddress.Create($"{name.ToLowerInvariant()}@bbg.example").Value, name, "hashed:" + Password, role,
            FixedClock.At(2026, 12, 1).Now).Value;
        _accounts.Add(account);
        return account;
    }

    private Task<Result> Remove(Guid captain, Guid rider, string password = Password) =>
        new RemoveRiderHandler(_accounts, new PlainHasher(), new AccountEraser(_accounts, _tokens, _erasure, new CountingUnitOfWork()))
            .HandleAsync(new RemoveRiderCommand(captain, rider, password), CancellationToken.None);

    [Fact]
    public async Task A_captain_removes_a_rider_everywhere()
    {
        Assert.True((await Remove(_captain.Id, _rider.Id)).IsSuccess);
        Assert.Equal([_rider.Id], _erasure.Erased);
        Assert.Equal([_captain], _accounts.Items);
    }

    [Fact]
    public async Task Refusals_erase_nothing()
    {
        var other = Add("Other", UserRole.Admin);

        Assert.Equal(IdentityErrors.WrongPassword, (await Remove(_captain.Id, _rider.Id, "guess1234567")).Error);
        Assert.Equal(IdentityErrors.CannotRemoveYourself, (await Remove(_captain.Id, _captain.Id)).Error);
        Assert.Equal(IdentityErrors.CannotRemoveCaptain, (await Remove(_captain.Id, other.Id)).Error);
        Assert.Equal(IdentityErrors.CaptainsOnly, (await Remove(_rider.Id, other.Id)).Error);
        Assert.Equal(IdentityErrors.AccountNotFound, (await Remove(_captain.Id, Guid.NewGuid())).Error);
        Assert.Empty(_erasure.Erased);
        Assert.Equal(3, _accounts.Items.Count);
    }

    [Fact]
    public async Task Keeps_the_account_when_a_service_could_not_erase()
    {
        _erasure.Outcome = IdentityErrors.ErasureIncomplete;
        Assert.Equal(IdentityErrors.RiderErasureIncomplete, (await Remove(_captain.Id, _rider.Id)).Error);
        Assert.Equal(2, _accounts.Items.Count);
    }

    [Fact]
    public async Task Lists_accounts_in_pages_and_by_search()
    {
        var handler = new ListAccountsHandler(_accounts);

        var first = (await handler.HandleAsync(new ListAccountsQuery(null, 1, 1), CancellationToken.None)).Value;
        Assert.True(first.HasMore);
        Assert.Equal(("Captain", "admin"), (first.Items.Single().DisplayName, first.Items.Single().Role));

        var found = (await handler.HandleAsync(new ListAccountsQuery("rider@", 1, 50), CancellationToken.None)).Value;
        Assert.False(found.HasMore);
        Assert.Equal(_rider.Id, found.Items.Single().Id);

        Assert.True((await handler.HandleAsync(new ListAccountsQuery(null, 0, 50), CancellationToken.None)).IsFailure);
    }
}
