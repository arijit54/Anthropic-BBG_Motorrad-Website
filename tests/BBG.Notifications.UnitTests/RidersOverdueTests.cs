using BBG.Contracts.Tracking;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.IntegrationEvents;

namespace BBG.Notifications.UnitTests;

public sealed class RidersOverdueTests
{
    private sealed class Recorder : INotificationDispatcher
    {
        public List<NotificationMessage> Sent { get; } = [];
        public Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken ct) { Sent.Add(message); return Task.CompletedTask; }
        public Task BroadcastAsync(NotificationMessage message, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task The_leader_reads_who_is_silent_for_how_long_and_where_without_an_alarm()
    {
        var now = DateTimeOffset.UtcNow;
        var sent = new Recorder();
        await new RidersOverdueNotifier(sent).HandleAsync(new RidersOverdue(Guid.NewGuid(), "Zuluk", now,
            [new(Guid.NewGuid(), "Asha", now.AddMinutes(-31), 27.3, 88.6), new(Guid.NewGuid(), "Vikram", now.AddMinutes(-150), 27.4, 88.7)], [Guid.NewGuid()]), default);

        var message = Assert.Single(sent.Sent);
        Assert.Equal("2 riders haven't been heard from", message.Title);
        Assert.Contains("Asha: last heard from 31 min ago, at https://maps.google.com/?q=27.3,88.6", message.Body);
        Assert.Contains("Asha: 31 min, Vikram: 2.5 hours", message.Push!.Body);
        Assert.False(message.Push.Ring);
        Assert.Equal(32, message.Push.CollapseKey!.Length);
    }
}
