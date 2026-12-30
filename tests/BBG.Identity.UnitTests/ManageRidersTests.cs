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

    private Task<Result> SetCaptain(Guid by, Guid rider, bool isCaptain, string password = Password) =>
        new SetCaptainHandler(_accounts, new PlainHasher(), new CountingUnitOfWork(), FixedClock.At(2026, 12, 30))
            .HandleAsync(new SetCaptainCommand(by, rider, isCaptain, password), CancellationToken.None);

    private Task Promote(string listed) => new PromoteCaptainsHandler(_accounts,
        new BBG.Identity.Infrastructure.Security.ConfiguredRoleAssignmentPolicy(Microsoft.Extensions.Options.Options.Create(
            new BBG.Identity.Infrastructure.Security.BootstrapOptions { AdminEmails = [listed] })), new CountingUnitOfWork())
        .HandleAsync(new PromoteCaptainsCommand(), CancellationToken.None);

    [Fact]
    public async Task A_captain_makes_a_rider_captain_and_takes_the_role_away_again()
    {
        Assert.True((await SetCaptain(_captain.Id, _rider.Id, true)).IsSuccess);
        Assert.Equal(UserRole.Admin, _rider.Role);
        Assert.True((await SetCaptain(_captain.Id, _rider.Id, false)).IsSuccess);
        Assert.Equal(UserRole.Member, _rider.Role);
        Assert.Contains(_rider, _accounts.Items); // still a rider
    }

    [Fact]
    public async Task Changing_a_captain_needs_a_captain_their_password_and_someone_else()
    {
        Assert.Equal(IdentityErrors.CaptainsOnly, (await SetCaptain(_rider.Id, _captain.Id, false)).Error);
        Assert.Equal(IdentityErrors.WrongPassword, (await SetCaptain(_captain.Id, _rider.Id, true, "guess1234567")).Error);
        Assert.Equal(IdentityErrors.CannotDemoteYourself, (await SetCaptain(_captain.Id, _captain.Id, false)).Error);
        Assert.Equal(IdentityErrors.AccountNotFound, (await SetCaptain(_captain.Id, Guid.NewGuid(), true)).Error);
        Assert.Equal((UserRole.Admin, UserRole.Member), (_captain.Role, _rider.Role));
    }

    [Fact]
    public async Task The_captain_list_does_not_bring_back_a_removed_captain_unless_none_is_left()
    {
        await SetCaptain(_captain.Id, _rider.Id, true);
        await SetCaptain(_captain.Id, _rider.Id, false);
        await Promote("rider@bbg.example");
        Assert.Equal(UserRole.Member, _rider.Role);

        _accounts.Remove(_captain);
        await Promote("rider@bbg.example");
        Assert.Equal(UserRole.Admin, _rider.Role);
    }
}
