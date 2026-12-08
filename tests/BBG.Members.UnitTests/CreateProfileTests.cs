using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using BBG.Members.Domain;
using BBG.Testing;

namespace BBG.Members.UnitTests;

public class CreateProfileTests
{
    private sealed class InMemoryMembers : IMemberRepository, IUnitOfWork
    {
        public List<Member> All { get; } = [];
        public Task<Member?> GetAsync(Guid memberId, CancellationToken cancellationToken) => Task.FromResult(All.Find(m => m.Id == memberId));
        public Task<bool> ExistsAsync(Guid memberId, CancellationToken cancellationToken) => Task.FromResult(All.Exists(m => m.Id == memberId));
        public Task<bool> HandleTakenAsync(string handle, Guid exceptMemberId, CancellationToken cancellationToken) =>
            Task.FromResult(All.Exists(m => m.Handle == handle && m.Id != exceptMemberId));
        public void Add(Member member) => All.Add(member);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task Every_new_rider_is_listed_under_a_free_handle_made_from_their_name()
    {
        var store = new InMemoryMembers();
        var handler = new CreateProfileHandler(store, store, FixedClock.At(2026, 1, 1));

        foreach (var _ in Enumerable.Range(0, 3))
        {
            var result = await handler.HandleAsync(
                new CreateProfileCommand(Guid.NewGuid(), "asha@bbg.example", "Asha Rao", "+91 98450 00000", "Kolkata"), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        Assert.Equal(["asha-rao", "asha-rao-2", "asha-rao-3"], store.All.Select(m => m.Handle));
    }
}
