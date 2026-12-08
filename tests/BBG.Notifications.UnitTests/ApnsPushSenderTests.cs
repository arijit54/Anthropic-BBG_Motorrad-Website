using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using BBG.Notifications.Infrastructure.Push;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using BBG.Testing;

namespace BBG.Notifications.UnitTests;

/// <summary>The iPhone app's alerts: sent straight to Apple, signed with the team's .p8 key.</summary>
public class ApnsPushSenderTests
{
    private const string Token = "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90";

    private sealed class FakeApple(HttpStatusCode status, string body = "") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private static readonly PushPayload Sos = new("SOS: Asha needs help", "Crash · West Sikkim. Tap to see where.", "rides/r1/live",
        "0123456789abcdef0123456789abcdef", NotificationCategory.SosRaised);

    private static (ApnsPushSender Sender, FakeApple Apple, ECDsa Key, FixedClock Clock) Sender(HttpStatusCode status, string body = "")
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var options = Options.Create(new PushOptions
        {
            Apns = new ApnsOptions { KeyId = "ABC123DEFG", TeamId = "TEAM456789", PrivateKey = key.ExportPkcs8PrivateKeyPem() }
        });
        var clock = new FixedClock(DateTimeOffset.Parse("2026-12-08T10:00:00Z"));
        var apple = new FakeApple(status, body);
        var http = new HttpClient(apple) { BaseAddress = new Uri(options.Value.Apns.Host) };
        return (new ApnsPushSender(http, new ApnsTokenSigner(options, clock), options, NullLogger<ApnsPushSender>.Instance), apple, key, clock);
    }

    private static PushDevice Device() => PushDevice.Register(Guid.NewGuid(), PushPlatform.Apns, Token, null, null, DateTimeOffset.UtcNow).Value;

    private static byte[] FromBase64Url(string s) =>
        Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + (4 - s.Length % 4) % 4, '='));

    [Theory]
    [InlineData(Token, true)]
    [InlineData("A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90", true)]
    [InlineData("a1b2c3", false)]                                                                // too short
    [InlineData("a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f9z", false)]   // not hex
    [InlineData("../../3/device/a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c", false)] // no path tricks
    public void Only_hex_device_tokens_are_accepted(string token, bool accepted) =>
        Assert.Equal(accepted, PushDevice.Register(Guid.NewGuid(), PushPlatform.Apns, token, null, null, DateTimeOffset.UtcNow).IsSuccess);

    [Fact]
    public async Task An_sos_goes_to_apple_as_a_time_sensitive_alert_that_collapses()
    {
        var (sender, apple, _, _) = Sender(HttpStatusCode.OK);

        Assert.Equal(PushOutcome.Delivered, await sender.SendAsync(Device(), Sos, CancellationToken.None));

        var request = apple.Request!;
        Assert.Equal($"https://api.push.apple.com/3/device/{Token}", request.RequestUri!.ToString());
        Assert.Equal(HttpVersion.Version20, request.Version);
        Assert.Equal("com.bbgmotorrad.app", request.Headers.GetValues("apns-topic").Single());
        Assert.Equal("alert", request.Headers.GetValues("apns-push-type").Single());
        Assert.Equal("10", request.Headers.GetValues("apns-priority").Single());
        Assert.Equal(Sos.CollapseKey, request.Headers.GetValues("apns-collapse-id").Single());

        using var body = JsonDocument.Parse(apple.Body);
        var aps = body.RootElement.GetProperty("aps");
        Assert.Equal(Sos.Title, aps.GetProperty("alert").GetProperty("title").GetString());
        Assert.Equal(Sos.Body, aps.GetProperty("alert").GetProperty("body").GetString());
        Assert.Equal("time-sensitive", aps.GetProperty("interruption-level").GetString());
        Assert.Equal("default", aps.GetProperty("sound").GetString());
        Assert.Equal("rides/r1/live", body.RootElement.GetProperty("link").GetString());
    }

    [Fact]
    public async Task The_bearer_token_is_an_es256_jwt_apple_can_verify_and_is_reused_for_40_minutes()
    {
        var (sender, apple, key, clock) = Sender(HttpStatusCode.OK);
        await sender.SendAsync(Device(), Sos, CancellationToken.None);
        var first = apple.Request!.Headers.Authorization!;
        Assert.Equal("bearer", first.Scheme);

        var parts = first.Parameter!.Split('.');
        using var header = JsonDocument.Parse(FromBase64Url(parts[0]));
        using var claims = JsonDocument.Parse(FromBase64Url(parts[1]));
        Assert.Equal("ES256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal("ABC123DEFG", header.RootElement.GetProperty("kid").GetString());
        Assert.Equal("TEAM456789", claims.RootElement.GetProperty("iss").GetString());
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), claims.RootElement.GetProperty("iat").GetInt64());
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), FromBase64Url(parts[2]),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

        clock.Now += TimeSpan.FromMinutes(30);
        await sender.SendAsync(Device(), Sos, CancellationToken.None);
        Assert.Equal(first.Parameter, apple.Request!.Headers.Authorization!.Parameter);

        clock.Now += TimeSpan.FromMinutes(15);
        await sender.SendAsync(Device(), Sos, CancellationToken.None);
        Assert.NotEqual(first.Parameter, apple.Request!.Headers.Authorization!.Parameter);
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone, "{\"reason\":\"Unregistered\"}", PushOutcome.DeviceGone)]
    [InlineData(HttpStatusCode.BadRequest, "{\"reason\":\"BadDeviceToken\"}", PushOutcome.DeviceGone)]
    [InlineData(HttpStatusCode.BadRequest, "{\"reason\":\"DeviceTokenNotForTopic\"}", PushOutcome.DeviceGone)]
    [InlineData(HttpStatusCode.Forbidden, "{\"reason\":\"InvalidProviderToken\"}", PushOutcome.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, "{\"reason\":\"TooManyRequests\"}", PushOutcome.Failed)]
    public async Task Apples_answers_decide_whether_the_device_is_forgotten(HttpStatusCode status, string body, PushOutcome expected)
    {
        var (sender, _, _, _) = Sender(status, body);
        Assert.Equal(expected, await sender.SendAsync(Device(), Sos, CancellationToken.None));
    }

    [Fact]
    public void Apns_appears_as_a_platform_once_configured()
    {
        var off = new PushConfiguration(Options.Create(new PushOptions())).Describe();
        Assert.DoesNotContain("apns", off.Platforms);

        var on = new PushConfiguration(Options.Create(new PushOptions
        {
            Apns = new ApnsOptions { KeyId = "k", TeamId = "t", PrivateKey = "p" }
        })).Describe();
        Assert.Contains("apns", on.Platforms);
    }
}
