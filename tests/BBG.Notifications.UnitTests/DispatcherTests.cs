using System.Runtime.CompilerServices;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;
using BBG.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.Notifications.UnitTests;

public class DispatcherTests
{
    private sealed class Directory(params RecipientContact[] contacts) : IMemberContactDirectory
    {
        public Task<RecipientContact?> FindAsync(Guid memberId, CancellationToken ct) => Task.FromResult(contacts.SingleOrDefault(c => c.MemberId == memberId));

        public async IAsyncEnumerable<RecipientContact> GetAllAsync([EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var c in contacts) { await Task.Yield(); yield return c; }
        }
    }

    private sealed class RecordingChannel(string name, bool fail = false) : INotificationChannel
    {
        public string Name => name;
        public List<(Guid MemberId, Guid EventId)> Delivered { get; } = [];

        public Task DeliverAsync(RecipientContact recipient, NotificationMessage message, CancellationToken ct)
        {
            if (fail) throw new InvalidOperationException("SMTP down");
            Delivered.Add((recipient.MemberId, message.SourceEventId));
            return Task.CompletedTask;
        }
    }

    internal sealed class InMemoryNotifications : INotificationRepository
    {
        public List<Notification> Items { get; } = [];
        public Task<Notification?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(n => n.Id == id));
        public Task<bool> ExistsAsync(Guid sourceEventId, Guid recipientId, CancellationToken ct) =>
            Task.FromResult(Items.Any(n => n.SourceEventId == sourceEventId && n.RecipientId == recipientId));
        public void Add(Notification notification) => Items.Add(notification);
        public Task RemoveOlderAsync(NotificationCategory category, Guid exceptSourceEventId, CancellationToken ct)
        {
            Items.RemoveAll(n => n.Category == category && n.SourceEventId != exceptSourceEventId);
            return Task.CompletedTask;
        }
    }

    private static readonly RecipientContact Asha = new(Guid.NewGuid(), "Asha", "asha@bbg.example");
    private static readonly RecipientContact Vikram = new(Guid.NewGuid(), "Vikram", "vikram@bbg.example");
    private static NotificationMessage Message() => new(Guid.NewGuid(), NotificationCategory.RideScheduled, "New ride", "Body");

    [Fact]
    public async Task A_failing_channel_does_not_block_the_others()
    {
        var broken = new RecordingChannel("email", fail: true);
        var working = new RecordingChannel("in-app");
        var dispatcher = new NotificationDispatcher([broken, working], new Directory(Asha), NullLogger<NotificationDispatcher>.Instance);

        await dispatcher.SendToMembersAsync([Asha.MemberId], Message(), CancellationToken.None);

        Assert.Single(working.Delivered);
    }

    [Fact]
    public async Task Broadcast_reaches_every_member_and_unknown_members_are_skipped()
    {
        var channel = new RecordingChannel("in-app");
        var dispatcher = new NotificationDispatcher([channel], new Directory(Asha, Vikram), NullLogger<NotificationDispatcher>.Instance);

        await dispatcher.BroadcastAsync(Message(), CancellationToken.None);
        await dispatcher.SendToMembersAsync([Guid.NewGuid()], Message(), CancellationToken.None);

        Assert.Equal(2, channel.Delivered.Count);
    }

    [Fact]
    public async Task InApp_channel_is_idempotent_per_event_and_recipient()
    {
        var store = new InMemoryNotifications();
        var channel = new InAppNotificationChannel(store, new CountingUnitOfWork(), FixedClock.At(2026, 1, 1));
        var message = Message();

        await channel.DeliverAsync(Asha, message, CancellationToken.None);
        await channel.DeliverAsync(Asha, message, CancellationToken.None);

        Assert.Single(store.Items);
    }
}

public class DispatcherOrderTests
{
    private sealed class Directory(params RecipientContact[] contacts) : IMemberContactDirectory
    {
        public Task<RecipientContact?> FindAsync(Guid memberId, CancellationToken ct) => Task.FromResult(contacts.SingleOrDefault(c => c.MemberId == memberId));
        public async IAsyncEnumerable<RecipientContact> GetAllAsync([EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var c in contacts) { await Task.Yield(); yield return c; }
        }
    }

    private sealed class Journal(string name, List<string> log) : INotificationChannel
    {
        public string Name => name;
        public Task DeliverAsync(RecipientContact recipient, NotificationMessage message, CancellationToken ct)
        {
            log.Add($"{name}:{recipient.FullName}");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Each_channel_reaches_everyone_before_the_next_channel_starts()
    {
        var log = new List<string>();
        var asha = new RecipientContact(Guid.NewGuid(), "Asha", "a@x");
        var vikram = new RecipientContact(Guid.NewGuid(), "Vikram", "v@x");
        var dispatcher = new NotificationDispatcher([new Journal("push", log), new Journal("email", log)], new Directory(asha, vikram),
            NullLogger<NotificationDispatcher>.Instance);

        await dispatcher.SendToMembersAsync([asha.MemberId, vikram.MemberId],
            new NotificationMessage(Guid.NewGuid(), NotificationCategory.SosRaised, "SOS", "Body"), CancellationToken.None);

        Assert.Equal(["push:Asha", "push:Vikram", "email:Asha", "email:Vikram"], log);
    }
}
