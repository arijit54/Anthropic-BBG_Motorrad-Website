namespace BBG.Notifications.Infrastructure.Push;

public sealed class PushOptions
{
    public const string SectionName = "Push";

    public FcmOptions Fcm { get; set; } = new();
    public WebPushOptions WebPush { get; set; } = new();
    public ApnsOptions Apns { get; set; } = new();

    /// <summary>Development: write pushes for unconfigured platforms to the log instead of dropping them.</summary>
    public bool LogWhenNotConfigured { get; set; }
}

/// <summary>Firebase Cloud Messaging (HTTP v1). Credentials are a Google service account with the Firebase Messaging scope.</summary>
public sealed class FcmOptions
{
    public string? ProjectId { get; set; }
    /// <summary>The service account key JSON itself (e.g. from a secret store / environment variable)…</summary>
    public string? ServiceAccountJson { get; set; }
    /// <summary>…or the path to a mounted key file.</summary>
    public string? ServiceAccountFile { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ProjectId)
        && (!string.IsNullOrWhiteSpace(ServiceAccountJson) || !string.IsNullOrWhiteSpace(ServiceAccountFile));
}

/// <summary>Web Push with VAPID (RFC 8292). Generate one key pair per deployment; the public key is given to browsers.</summary>
public sealed class WebPushOptions
{
    /// <summary>Contact for push services: a mailto: or https: URI.</summary>
    public string Subject { get; set; } = "mailto:rides@bbg-motorrad.example";
    /// <summary>P-256 public key, uncompressed, base64url (87 characters).</summary>
    public string? PublicKey { get; set; }
    /// <summary>P-256 private key, base64url (43 characters). A secret.</summary>
    public string? PrivateKey { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}

/// <summary>
/// Apple Push Notification service with token-based authentication: one .p8 signing key from the Apple
/// Developer account (Certificates, Identifiers &amp; Profiles → Keys, with "Apple Push Notifications service"
/// ticked). The same key works for every app on the team and does not expire.
/// </summary>
public sealed class ApnsOptions
{
    /// <summary>The key's 10-character Key ID.</summary>
    public string? KeyId { get; set; }
    /// <summary>The 10-character Team ID of the Apple Developer account.</summary>
    public string? TeamId { get; set; }
    /// <summary>The app's bundle identifier: the topic every alert is sent to.</summary>
    public string BundleId { get; set; } = "com.bbgmotorrad.app";
    /// <summary>The contents of the .p8 file (PEM, "-----BEGIN PRIVATE KEY-----"…). A secret.</summary>
    public string? PrivateKey { get; set; }
    /// <summary>
    /// Development builds installed from Xcode get sandbox tokens; TestFlight and App Store builds get
    /// production tokens. Leave false for TestFlight and the App Store.
    /// </summary>
    public bool UseSandbox { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(KeyId) && !string.IsNullOrWhiteSpace(TeamId)
        && !string.IsNullOrWhiteSpace(BundleId) && !string.IsNullOrWhiteSpace(PrivateKey);

    public string Host => UseSandbox ? "https://api.sandbox.push.apple.com/" : "https://api.push.apple.com/";
}
