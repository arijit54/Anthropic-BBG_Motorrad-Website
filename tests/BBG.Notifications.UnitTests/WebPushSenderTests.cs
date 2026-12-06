using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using BBG.Notifications.Infrastructure.Push;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.UnitTests;

/// <summary>
/// Sends through the real Web Push sender to a fake push service, then decrypts the body the way a
/// browser does (RFC 8291, aes128gcm) with the browser's own key: proof the payload is readable.
/// </summary>
public class WebPushSenderTests
{
    private sealed class FakePushService(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public byte[] Body { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsByteArrayAsync(ct);
            return new HttpResponseMessage(status);
        }
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] PublicKey(ECDiffieHellman key)
    {
        var p = key.ExportParameters(false);
        return [0x04, .. p.Q.X!, .. p.Q.Y!];
    }

    private static (WebPushSender Sender, FakePushService Service) Sender(HttpStatusCode status)
    {
        using var vapid = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var options = Options.Create(new PushOptions
        {
            WebPush = new WebPushOptions { PublicKey = B64(PublicKey(vapid)), PrivateKey = B64(vapid.ExportParameters(true).D!) }
        });
        var service = new FakePushService(status);
        return (new WebPushSender(new HttpClient(service), options, NullLogger<WebPushSender>.Instance), service);
    }

    private static readonly PushPayload Sos = new("SOS: Asha needs help", "Crash · West Sikkim. Tap to see where.", "rides/r1/live",
        "0123456789abcdef0123456789abcdef", NotificationCategory.SosRaised);

    [Fact]
    public async Task The_browser_can_decrypt_an_urgent_sos()
    {
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var authSecret = RandomNumberGenerator.GetBytes(16);
        var device = PushDevice.Register(Guid.NewGuid(), PushPlatform.WebPush, "https://fcm.googleapis.com/fcm/send/abc",
            B64(PublicKey(browser)), B64(authSecret), DateTimeOffset.UtcNow).Value;
        var (sender, service) = Sender(HttpStatusCode.Created);

        Assert.Equal(PushOutcome.Delivered, await sender.SendAsync(device, Sos, CancellationToken.None));

        var request = service.Request!;
        Assert.Equal("https://fcm.googleapis.com/fcm/send/abc", request.RequestUri!.ToString());
        Assert.Equal("high", request.Headers.GetValues("Urgency").Single());
        Assert.Equal(Sos.CollapseKey, request.Headers.GetValues("Topic").Single());
        Assert.StartsWith("vapid", request.Headers.Authorization!.Scheme);
        Assert.Equal("aes128gcm", request.Content!.Headers.ContentEncoding.Single());

        var json = JsonDocument.Parse(Decrypt(service.Body, browser, authSecret)).RootElement;
        Assert.Equal("SOS: Asha needs help", json.GetProperty("title").GetString());
        Assert.Equal("rides/r1/live", json.GetProperty("link").GetString());
        Assert.Equal("SosRaised", json.GetProperty("category").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone, PushOutcome.DeviceGone)]
    [InlineData(HttpStatusCode.NotFound, PushOutcome.DeviceGone)]
    [InlineData(HttpStatusCode.TooManyRequests, PushOutcome.Failed)]
    public async Task Expired_subscriptions_are_reported_as_gone(HttpStatusCode status, PushOutcome expected)
    {
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var device = PushDevice.Register(Guid.NewGuid(), PushPlatform.WebPush, "https://fcm.googleapis.com/fcm/send/abc",
            B64(PublicKey(browser)), B64(RandomNumberGenerator.GetBytes(16)), DateTimeOffset.UtcNow).Value;
        var (sender, _) = Sender(status);

        Assert.Equal(expected, await sender.SendAsync(device, Sos, CancellationToken.None));
    }

    /// <summary>RFC 8291 + RFC 8188 decryption, as the browser does it.</summary>
    private static string Decrypt(byte[] body, ECDiffieHellman browser, byte[] authSecret)
    {
        var salt = body[..16];
        var idLength = body[20];
        var serverPublic = body[21..(21 + idLength)];
        var cipher = body[(21 + idLength)..];

        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = serverPublic[1..33], Y = serverPublic[33..65] }
        });
        var shared = browser.DeriveRawSecretAgreement(server.PublicKey);

        byte[] keyInfo = [.. Encoding.ASCII.GetBytes("WebPush: info"), 0, .. PublicKey(browser), .. serverPublic];
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, authSecret, keyInfo);
        var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, [.. Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm"), 0]);
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, [.. Encoding.ASCII.GetBytes("Content-Encoding: nonce"), 0]);

        var plain = new byte[cipher.Length - 16];
        using var aes = new AesGcm(cek, 16);
        aes.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);

        var end = Array.LastIndexOf(plain, (byte)2); // final record delimiter, then padding
        return Encoding.UTF8.GetString(plain, 0, end);
    }
}
