using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Domain;
using BBG.Notifications.Infrastructure.Push;
using BBG.Testing;

namespace BBG.Notifications.UnitTests;

public class BikeReminderTests
{
    private static readonly Guid Asha = Guid.NewGuid();

    private static DueBikeReminder Reminder(string kind, string stage, int? days = null, int? km = null, string? label = null) =>
        new(Guid.NewGuid(), Asha, Guid.NewGuid(), "KTM 390", kind, label, stage, days is { } d ? new DateOnly(2027, 1, 10).AddDays(d) : null, days, km);

    private sealed class Rig(params DueBikeReminder[] due) : IBikeReminderSource, INotificationRepository, INotificationDispatcher
    {
        public List<NotificationMessage> Sent { get; } = [];
        public Task<IReadOnlyList<DueBikeReminder>> ListDueAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<DueBikeReminder>>(due);
        public Task<bool> ExistsAsync(Guid source, Guid recipient, CancellationToken ct) => Task.FromResult(Sent.Exists(m => m.SourceEventId == source));
        public Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken ct) { Sent.Add(message); return Task.CompletedTask; }
        public Task BroadcastAsync(NotificationMessage message, CancellationToken ct) => throw new NotSupportedException();
        public Task<Notification?> GetAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public void Add(Notification notification) => throw new NotSupportedException();
        public Task RemoveOlderAsync(NotificationCategory category, Guid except, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> RunAsync(int utcHour) =>
            new BikeReminderNotifier(this, this, this, new FixedClock(new DateTimeOffset(2027, 1, 10, utcHour, 0, 0, TimeSpan.Zero))).SendDueAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Each_reminder_goes_out_once_and_only_by_day()
    {
        var rig = new Rig(Reminder("ChainLube", "Due", km: -20), Reminder("Insurance", "Soon", days: 14));

        Assert.Equal(0, await rig.RunAsync(utcHour: 1));   // 06:30 in India
        Assert.Equal(0, await rig.RunAsync(utcHour: 16));  // 21:30
        Assert.Equal(2, await rig.RunAsync(utcHour: 4));
        Assert.Equal(0, await rig.RunAsync(utcHour: 5));
        Assert.All(rig.Sent, m => Assert.StartsWith("/garage?bike=", m.Push!.Link));
    }

    [Fact]
    public void It_says_what_and_when()
    {
        Assert.Equal(("Insurance expires in 14 days", "KTM 390: valid until 24 Jan 2027. Once it's renewed, enter the new date in My garage."),
            BikeReminderNotifier.Text(Reminder("Insurance", "Soon", days: 14)));
        Assert.Equal("PUC certificate expires tomorrow", BikeReminderNotifier.Text(Reminder("Puc", "Due", days: 1)).Title);
        Assert.Equal(("Engine oil change due soon", "KTM 390: about 250 km to go. When it's done, mark it in My garage."),
            BikeReminderNotifier.Text(Reminder("EngineOil", "Soon", days: 90, km: 250)));
        Assert.Equal(("Fork seals due", "KTM 390: 1,200 km over, due on 9 Jan 2027. When it's done, mark it in My garage."),
            BikeReminderNotifier.Text(Reminder("Other", "Due", days: -1, km: -1200, label: "Fork seals")));
    }

    [Fact]
    public void A_reminder_never_sounds_like_an_sos_on_older_apps()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(FcmPushSender.BuildMessage("t", new PushPayload("x", "y", "/garage", "k", NotificationCategory.BikeReminder)));
        Assert.Contains("\"category\":\"AppUpdate\"", json);
        Assert.Contains("\"kind\":\"BikeReminder\"", json);
    }
}
