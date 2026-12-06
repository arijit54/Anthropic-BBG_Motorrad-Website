using BBG.Contracts.Rides;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.IntegrationEvents;
using BBG.Notifications.Domain;

namespace BBG.Notifications.UnitTests;

public class RideUpdatedNotifierTests
{
    private sealed class RecordingDispatcher : INotificationDispatcher
    {
        public List<(IReadOnlyList<Guid> To, NotificationMessage Message)> Sent { get; } = [];

        public Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken cancellationToken)
        {
            Sent.Add((memberIds.ToList(), message));
            return Task.CompletedTask;
        }

        public Task BroadcastAsync(NotificationMessage message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Ride changes go only to riders holding seats.");
    }

    private static RideUpdated Updated(params string[] changes) => new(
        Guid.NewGuid(), "Sea breeze", new DateTimeOffset(2026, 3, 8, 0, 30, 0, TimeSpan.Zero),
        "Esplanade", "Digha beach", 185, changes, [Guid.NewGuid()]);

    [Fact]
    public async Task Tells_riders_about_a_new_route_and_time()
    {
        var dispatcher = new RecordingDispatcher();

        await new RideUpdatedNotifier(dispatcher).HandleAsync(
            Updated(RideUpdatedChanges.StartTime, RideUpdatedChanges.Route), CancellationToken.None);

        var (_, message) = Assert.Single(dispatcher.Sent);
        Assert.Equal(NotificationCategory.RideUpdated, message.Category);
        Assert.Contains("Esplanade → Digha beach, 185 km", message.Body);
        Assert.Contains("New start:", message.Body);
    }

    [Fact]
    public async Task Stays_quiet_about_changes_that_do_not_affect_riders()
    {
        var dispatcher = new RecordingDispatcher();

        await new RideUpdatedNotifier(dispatcher).HandleAsync(
            Updated(RideUpdatedChanges.Description, RideUpdatedChanges.Capacity), CancellationToken.None);

        Assert.Empty(dispatcher.Sent);
    }
}
