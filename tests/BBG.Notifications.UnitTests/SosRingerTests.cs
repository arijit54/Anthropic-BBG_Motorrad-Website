using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Contracts.Tracking;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.IntegrationEvents;
using BBG.Notifications.Domain;
using BBG.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.Notifications.UnitTests;

public class SosRingerTests
{
    private static readonly Guid Vikram = Guid.NewGuid();
    private static readonly DateTimeOffset Raised = new(2027, 1, 21, 6, 0, 0, TimeSpan.Zero);

    private sealed class Devices : IPushDeviceRepository
    {
        public List<PushDevice> Items { get; } = [];
        public Task<PushDevice?> FindByTokenAsync(string token, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(d => d.Token == token));
        public Task<IReadOnlyList<PushDevice>> ListForMemberAsync(Guid memberId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PushDevice>>(Items.Where(d => d.MemberId == memberId).ToList());
        public Task<IReadOnlyList<PushDevice>> ListForPlatformAsync(PushPlatform platform, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PushDevice>>(Items.Where(d => d.Platform == platform).ToList());
        public void Add(PushDevice device) => Items.Add(device);
        public void Remove(PushDevice device) => Items.Remove(device);
    }

    private sealed class Sender(PushPlatform platform) : IPushSender
    {
        public List<PushPayload> Sent { get; } = [];
        public PushPlatform Platform => platform;
        public Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken ct)
        {
            Sent.Add(payload);
            return Task.FromResult(PushOutcome.Delivered);
        }
    }

    private sealed class Dispatcher(PushNotificationChannel push) : INotificationDispatcher
    {
        public async Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken ct)
        {
            foreach (var id in memberIds) await push.DeliverAsync(new RecipientContact(id, "Rider", "r@x"), message, ct);
        }
        public Task BroadcastAsync(NotificationMessage message, CancellationToken ct) => Task.CompletedTask;
    }

    private readonly Devices _devices = new();
    private readonly Sender _android = new(PushPlatform.Fcm), _iphone = new(PushPlatform.WebPush);
    private readonly FixedClock _clock = new(Raised);
    private readonly SosRinger _ringer;
    private readonly Dispatcher _dispatcher;
    private readonly SosRaised _sos = new(Guid.NewGuid(), Guid.NewGuid(), "Zuluk", Guid.NewGuid(), "Asha", 27.3, 88.6, "Crash", Raised, [Vikram]);

    public SosRingerTests()
    {
        _devices.Add(PushDevice.Register(Vikram, PushPlatform.Fcm, "android", null, null, Raised).Value);
        _devices.Add(PushDevice.Register(Vikram, PushPlatform.WebPush, "https://web.push.apple.com/x", "k", "a", Raised).Value);
        var channel = new PushNotificationChannel(_devices, [_android, _iphone], new CountingUnitOfWork(), NullLogger<PushNotificationChannel>.Instance);
        _dispatcher = new Dispatcher(channel);
        var services = new ServiceCollection().AddSingleton(channel).BuildServiceProvider();
        _ringer = new SosRinger(services.GetRequiredService<IServiceScopeFactory>(), _clock, NullLogger<SosRinger>.Instance);
    }

    private Task Raise() => new SosRaisedNotifier(_dispatcher, _ringer).HandleAsync(_sos, default);

    private Task Respond() => new SosAcknowledgedNotifier(_dispatcher, _ringer).HandleAsync(
        new SosAcknowledged(_sos.AlertId, _sos.RideId, _sos.RideTitle, _sos.MemberId, _sos.MemberName, "Vikram", [Vikram]), default);

    private async Task Wait(TimeSpan time)
    {
        for (var until = _clock.Now + time; _clock.Now < until;)
        {
            _clock.Now = _clock.Now.AddSeconds(1);
            await _ringer.TickAsync(default);
        }
    }

    [Fact]
    public async Task An_answered_alert_raised_again_later_rings_again()
    {
        await Raise();
        await Respond();
        await Wait(TimeSpan.FromMinutes(11));
        var before = _android.Sent.Count;

        await new SosRaisedNotifier(_dispatcher, _ringer).HandleAsync(
            _sos with { RaisedAt = _clock.Now, PressedAt = _clock.Now.AddMinutes(-35) }, default);

        Assert.Equal(before + 1, _android.Sent.Count);
        Assert.True(_android.Sent[^1].Ring);
        Assert.Contains("Pressed 35 min ago, no signal until now", _android.Sent[^1].Body);
    }

    [Fact]
    public async Task Iphones_and_browsers_are_rung_again_until_someone_responds_and_android_rings_by_itself()
    {
        await Raise();
        await Wait(TimeSpan.FromSeconds(30));

        Assert.True(Assert.Single(_android.Sent).Ring);
        Assert.Equal(4, _iphone.Sent.Count);
        Assert.All(_iphone.Sent, p => Assert.True(p.Ring));

        await Respond();
        await Wait(TimeSpan.FromMinutes(2));

        Assert.Equal(2, _android.Sent.Count);
        Assert.Equal(5, _iphone.Sent.Count);
        foreach (var last in new[] { _android.Sent[^1], _iphone.Sent[^1] })
        {
            Assert.False(last.Ring);
            Assert.Equal("Vikram is helping Asha", last.Title);
            Assert.Equal(_iphone.Sent[0].CollapseKey, last.CollapseKey); // replaces the ringing alert
        }
    }

    [Fact]
    public async Task Closing_the_sos_stops_the_ringing_too()
    {
        await Raise();
        await new SosResolvedNotifier(_dispatcher, _ringer).HandleAsync(
            new SosResolved(_sos.AlertId, _sos.RideId, _sos.RideTitle, _sos.MemberId, "Asha", "Asha", true, [Vikram]), default);
        await Wait(TimeSpan.FromMinutes(1));

        Assert.Equal(2, _iphone.Sent.Count);
        Assert.False(_iphone.Sent[^1].Ring);
    }

    [Fact]
    public async Task With_no_response_every_phone_goes_quiet_after_the_limit_and_says_so()
    {
        await Raise();
        await Wait(SosRinger.Limit + TimeSpan.FromMinutes(1));

        Assert.Equal(60, _iphone.Sent.Count(p => p.Ring));
        foreach (var sent in new[] { _android.Sent, _iphone.Sent })
        {
            var last = Assert.Single(sent, p => !p.Ring);
            Assert.Same(last, sent[^1]);
            Assert.StartsWith("No one has responded yet.", last.Body);
        }
    }

    [Fact]
    public async Task An_answered_or_old_sos_delivered_late_does_not_ring()
    {
        await Respond();
        await Raise();
        Assert.False(_android.Sent[^1].Ring);

        _clock.Now = Raised + SosRinger.Limit;
        await new SosRaisedNotifier(_dispatcher, _ringer).HandleAsync(_sos with { AlertId = Guid.NewGuid() }, default);
        Assert.False(_android.Sent[^1].Ring);
        await Wait(TimeSpan.FromMinutes(1));
        Assert.DoesNotContain(_iphone.Sent, p => p.Ring);
    }

    [Fact]
    public async Task A_device_that_turned_alerts_off_stops_ringing()
    {
        await Raise();
        _devices.Items.RemoveAll(d => d.Platform == PushPlatform.WebPush);
        await Wait(TimeSpan.FromMinutes(1));
        Assert.Single(_iphone.Sent);
    }
}
