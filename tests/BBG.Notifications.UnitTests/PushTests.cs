using System.Net;
using System.Text.Json;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.UseCases;
using BBG.Notifications.Domain;
using BBG.Notifications.Infrastructure.Push;
using BBG.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.Notifications.UnitTests;

public class PushTests
{
    private static readonly Guid Asha = Guid.NewGuid(), Vikram = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);
    private const string ChromeEndpoint = "https://fcm.googleapis.com/fcm/send/abc123";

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

    private sealed class FakeSender(PushPlatform platform, PushOutcome outcome) : IPushSender
    {
        public List<(PushDevice Device, PushPayload Payload)> Sent { get; } = [];
        public PushPlatform Platform => platform;
        public Task<PushOutcome> SendAsync(PushDevice device, PushPayload payload, CancellationToken ct)
        {
            lock (Sent) Sent.Add((device, payload));
            return Task.FromResult(outcome);
        }
    }

    private static RegisterPushDeviceHandler Register(Devices devices) => new(devices, new CountingUnitOfWork(), new FixedClock(Now));

    private static NotificationMessage Sos(PushContent? push) =>
        new(Guid.NewGuid(), NotificationCategory.SosRaised, "SOS: Asha needs help", "Long inbox body", push);

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/x", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/x", true)]
    [InlineData("https://web.push.apple.com/x", true)]
    [InlineData("https://sg2p.notify.windows.com/w/?token=x", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/x", false)]        // not https
    [InlineData("https://fcm.googleapis.com:8443/x", false)]          // odd port
    [InlineData("https://evil.example/fcm.googleapis.com", false)]    // not a push service
    [InlineData("https://fcm.googleapis.com.evil.example/x", false)]
    [InlineData("https://169.254.169.254/latest/meta-data", false)]   // cloud metadata (SSRF)
    public void Only_real_browser_push_services_are_accepted(string endpoint, bool accepted) =>
        Assert.Equal(accepted, PushDevice.Register(Asha, PushPlatform.WebPush, endpoint, "p256dh-key", "auth-secret", Now).IsSuccess);

    [Fact]
    public void Web_push_needs_its_encryption_keys() =>
        Assert.True(PushDevice.Register(Asha, PushPlatform.WebPush, ChromeEndpoint, null, "auth", Now).IsFailure);

    [Fact]
    public async Task A_shared_phone_moves_to_whoever_signed_in_last()
    {
        var devices = new Devices();
        await Register(devices).HandleAsync(new RegisterPushDeviceCommand(Asha, "fcm", "token-1", null, null), CancellationToken.None);
        await Register(devices).HandleAsync(new RegisterPushDeviceCommand(Vikram, "fcm", "token-1", null, null), CancellationToken.None);

        Assert.Equal(Vikram, Assert.Single(devices.Items).MemberId);
    }

    [Fact]
    public async Task A_member_keeps_at_most_ten_devices_dropping_the_stalest()
    {
        var devices = new Devices();
        for (var i = 0; i < 12; i++)
        {
            await new RegisterPushDeviceHandler(devices, new CountingUnitOfWork(), new FixedClock(Now.AddMinutes(i)))
                .HandleAsync(new RegisterPushDeviceCommand(Asha, "fcm", $"token-{i}", null, null), CancellationToken.None);
        }

        Assert.Equal(PushDevice.MaxDevicesPerMember, devices.Items.Count);
        Assert.DoesNotContain(devices.Items, d => d.Token is "token-0" or "token-1");
    }

    [Fact]
    public async Task Unknown_platforms_are_rejected_and_unregister_only_touches_your_own_device()
    {
        var devices = new Devices();
        Assert.True((await Register(devices).HandleAsync(new RegisterPushDeviceCommand(Asha, "sms", "t", null, null), CancellationToken.None)).IsFailure);

        await Register(devices).HandleAsync(new RegisterPushDeviceCommand(Asha, "fcm", "token-1", null, null), CancellationToken.None);
        await new UnregisterPushDeviceHandler(devices, new CountingUnitOfWork()).HandleAsync(new UnregisterPushDeviceCommand(Vikram, "token-1"), CancellationToken.None);
        Assert.Single(devices.Items);

        await new UnregisterPushDeviceHandler(devices, new CountingUnitOfWork()).HandleAsync(new UnregisterPushDeviceCommand(Asha, "token-1"), CancellationToken.None);
        Assert.Empty(devices.Items);
    }

    [Fact]
    public async Task Push_goes_to_every_device_and_forgets_the_ones_that_are_gone()
    {
        var devices = new Devices();
        devices.Add(PushDevice.Register(Asha, PushPlatform.Fcm, "phone", null, null, Now).Value);
        devices.Add(PushDevice.Register(Asha, PushPlatform.WebPush, ChromeEndpoint, "k", "a", Now).Value);
        var fcm = new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered);
        var web = new FakeSender(PushPlatform.WebPush, PushOutcome.DeviceGone);
        var uow = new CountingUnitOfWork();
        var channel = new PushNotificationChannel(devices, [fcm, web], uow, NullLogger<PushNotificationChannel>.Instance);

        await channel.DeliverAsync(new RecipientContact(Asha, "Asha", "a@x"), Sos(new PushContent("Crash", "rides/1/live", "key")), CancellationToken.None);

        Assert.Equal("Crash", Assert.Single(fcm.Sent).Payload.Body);
        Assert.Single(web.Sent);
        Assert.Equal("phone", Assert.Single(devices.Items).Token);
        Assert.Equal(1, uow.Commits);
    }

    [Fact]
    public async Task Messages_without_push_content_are_never_pushed()
    {
        var devices = new Devices();
        devices.Add(PushDevice.Register(Asha, PushPlatform.Fcm, "phone", null, null, Now).Value);
        var fcm = new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered);
        var channel = new PushNotificationChannel(devices, [fcm], new CountingUnitOfWork(), NullLogger<PushNotificationChannel>.Instance);

        await channel.DeliverAsync(new RecipientContact(Asha, "Asha", "a@x"), Sos(push: null), CancellationToken.None);

        Assert.Empty(fcm.Sent);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{\"error\":{\"status\":\"NOT_FOUND\",\"details\":[{\"errorCode\":\"UNREGISTERED\"}]}}", true)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"The registration token is not a valid FCM registration token\"}}", true)]
    [InlineData(HttpStatusCode.Forbidden, "{\"error\":{\"details\":[{\"errorCode\":\"SENDER_ID_MISMATCH\"}]}}", true)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"Invalid JSON payload\"}}", false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", false)]
    [InlineData(HttpStatusCode.Unauthorized, "", false)]
    public void Fcm_errors_that_mean_the_device_is_gone(HttpStatusCode status, string body, bool gone) =>
        Assert.Equal(gone, FcmPushSender.IsDeviceGone(status, body));

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void Fcm_message_is_urgent_and_left_to_the_app_to_show(bool ring, string expected)
    {
        var json = JsonSerializer.SerializeToElement(FcmPushSender.BuildMessage("tok",
            new PushPayload("SOS: Asha needs help", "Crash", "rides/r/live", "alert-key", NotificationCategory.SosRaised, ring)));

        Assert.Equal("tok", json.GetProperty("token").GetString());
        Assert.Equal("HIGH", json.GetProperty("android").GetProperty("priority").GetString());
        Assert.Equal("alert-key", json.GetProperty("android").GetProperty("collapse_key").GetString());
        // With a "notification" part Android would show it once by itself, and the app could not keep it ringing.
        Assert.False(json.TryGetProperty("notification", out _));
        Assert.False(json.GetProperty("android").TryGetProperty("notification", out _));
        var data = json.GetProperty("data");
        Assert.Equal("SOS: Asha needs help", data.GetProperty("title").GetString());
        Assert.Equal("Crash", data.GetProperty("body").GetString());
        Assert.Equal("rides/r/live", data.GetProperty("link").GetString());
        Assert.Equal("alert-key", data.GetProperty("collapseKey").GetString());
        Assert.Equal(expected, data.GetProperty("ring").GetString());
    }

    // ---------- "Update available" ----------

    private sealed class Releases(params long[] published) : IAppReleaseSource, IAppReleaseRepository
    {
        public List<long> Announced { get; } = [];
        public string? Notes { get; init; }
        public Task<bool> IsPublishedAsync(long build, CancellationToken ct) => Task.FromResult(published.Contains(build));
        public Task<string?> GetNotesAsync(long build, CancellationToken ct) => Task.FromResult(Notes);
        public Task<bool> TryClaimAsync(AppRelease release, CancellationToken ct)
        {
            if (Announced.Any(b => b >= release.Build)) return Task.FromResult(false);
            Announced.Add(release.Build);
            return Task.FromResult(true);
        }
        public Task ReleaseClaimAsync(AppRelease release, CancellationToken ct) { Announced.Remove(release.Build); return Task.CompletedTask; }
    }

    private static readonly long FreshBuild = (Now.ToUnixTimeSeconds() - 1767225600) / 60 - 30; // built half an hour ago

    private static Task<BBG.BuildingBlocks.Common.Results.Result> Announce(Releases releases, FakeSender sender, long build, string version = "1.08", DispatcherTests.InMemoryNotifications? inbox = null)
    {
        var devices = new Devices();
        devices.Add(PushDevice.Register(Asha, PushPlatform.Fcm, "ashas-android", null, null, Now).Value);
        devices.Add(PushDevice.Register(Vikram, PushPlatform.Fcm, "vikrams-android", null, null, Now).Value);
        devices.Add(PushDevice.Register(Vikram, PushPlatform.WebPush, ChromeEndpoint, "k", "a", Now).Value);
        var push = new PushNotificationChannel(devices, [sender], new CountingUnitOfWork(), Microsoft.Extensions.Logging.Abstractions.NullLogger<PushNotificationChannel>.Instance);
        return new AnnounceAppReleaseHandler(releases, releases, push, devices, inbox ?? new(), new CountingUnitOfWork(), new FixedClock(Now), Microsoft.Extensions.Logging.Abstractions.NullLogger<AnnounceAppReleaseHandler>.Instance)
            .HandleAsync(new AnnounceAppReleaseCommand(build, version), CancellationToken.None);
    }

    [Fact]
    public async Task A_new_app_version_is_announced_once_to_android_phones_only()
    {
        var releases = new Releases(FreshBuild, FreshBuild - 1);
        var sender = new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered);

        Assert.True((await Announce(releases, sender, FreshBuild)).IsSuccess);
        Assert.Equal(["ashas-android", "vikrams-android"], sender.Sent.Select(s => s.Device.Token).Order());
        var payload = sender.Sent[0].Payload;
        Assert.Equal(("Update available", $"/app?update={FreshBuild}", false), (payload.Title, payload.Link, payload.Ring));
        Assert.Contains("1.08", payload.Body);

        Assert.True((await Announce(releases, sender, FreshBuild)).IsSuccess);     // again
        Assert.True((await Announce(releases, sender, FreshBuild - 1)).IsSuccess); // an older one afterwards
        Assert.Equal(2, sender.Sent.Count);
    }

    [Fact]
    public async Task The_new_version_is_in_the_inbox_of_riders_with_the_app_and_replaces_the_one_before()
    {
        var (releases, inbox) = (new Releases(FreshBuild - 1, FreshBuild), new DispatcherTests.InMemoryNotifications());
        inbox.Add(Notification.Create(Asha, Guid.NewGuid(), NotificationCategory.RideScheduled, "New ride", "", Now));
        await Announce(releases, new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered), FreshBuild - 1, "1.11", inbox);
        await Announce(releases, new FakeSender(PushPlatform.Fcm, PushOutcome.Failed), FreshBuild, "1.12", inbox); // no phone reachable…
        await Announce(releases, new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered), FreshBuild, "1.12", inbox); // …and tried again

        var updates = inbox.Items.Where(n => n.Category == NotificationCategory.AppUpdate).ToList();
        Assert.Equal(new[] { Asha, Vikram }.Order(), updates.Select(n => n.RecipientId).Order());
        Assert.All(updates, n => Assert.Equal("App version 1.12 is available", n.Title));
        Assert.Contains(inbox.Items, n => n.Title == "New ride");
    }

    [Fact]
    public async Task Riders_are_told_what_changed()
    {
        var (sender, inbox) = (new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered), new DispatcherTests.InMemoryNotifications());
        var releases = new Releases(FreshBuild) { Notes = $"- Shorter ride page\r\n\nnot a change\n- {new string('x', 300)}\n- Third {new string('y', 60)}" };
        await Announce(releases, sender, FreshBuild, "1.14", inbox);

        Assert.StartsWith("BBG Motorrad 1.14 is out.\n• Shorter ride page\n• xxx", sender.Sent[0].Payload.Body);
        Assert.EndsWith("x…\n+ 1 more\nTap to update.", sender.Sent[0].Payload.Body);
        Assert.StartsWith("What's new:\n• Shorter ride page\n• xxx", inbox.Items[0].Body);
        Assert.Contains("y\nOpen BBG Motorrad", inbox.Items[0].Body);
    }

    [Theory]
    [InlineData("https://objects.githubusercontent.com/notes", "- New")]
    [InlineData("https://evil.example/notes", null)]
    [InlineData(null, null)] // a release without notes
    public async Task The_changes_are_read_from_the_release_on_GitHub_only(string? file, string? expected)
    {
        var source = new BBG.Notifications.Infrastructure.Clients.GitHubAppReleaseSource(new HttpClient(new GitHub(file)),
            Microsoft.Extensions.Options.Options.Create(new BBG.Notifications.Infrastructure.Clients.AppReleaseOptions { Repository = "o/r" }));
        Assert.Equal(expected, await source.GetNotesAsync(7, CancellationToken.None));
    }

    private sealed class GitHub(string? file) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host != "github.com") return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("- New") });
            Assert.Equal("/o/r/releases/download/android-7/whats-new.txt", request.RequestUri.AbsolutePath);
            var answer = new HttpResponseMessage(file is null ? System.Net.HttpStatusCode.NotFound : System.Net.HttpStatusCode.Found);
            if (file is not null) answer.Headers.Location = new Uri(file);
            return Task.FromResult(answer);
        }
    }

    [Fact]
    public async Task Nobody_can_announce_anything_but_a_fresh_published_release()
    {
        var old = FreshBuild - 60 * 24;
        var releases = new Releases(old, FreshBuild);
        var sender = new FakeSender(PushPlatform.Fcm, PushOutcome.Delivered);

        Assert.Equal(AppReleaseErrors.NotPublished, (await Announce(releases, sender, FreshBuild + 5)).Error);
        Assert.Equal(AppReleaseErrors.NotNew, (await Announce(releases, sender, old)).Error);
        Assert.Equal(AppReleaseErrors.NotNew, (await Announce(releases, sender, long.MaxValue)).Error);
        Assert.Equal(AppReleaseErrors.InvalidVersion, (await Announce(releases, sender, FreshBuild, "1.08 visit evil.example")).Error);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task An_announcement_that_reached_no_phone_can_be_tried_again()
    {
        var releases = new Releases(FreshBuild);
        Assert.Equal(AppReleaseErrors.NotDelivered, (await Announce(releases, new FakeSender(PushPlatform.Fcm, PushOutcome.Failed), FreshBuild)).Error);
        Assert.Empty(releases.Announced);
    }
}
