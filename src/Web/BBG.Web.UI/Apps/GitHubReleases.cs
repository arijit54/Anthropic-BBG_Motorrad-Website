using System.Globalization;
using System.Text.Json;

namespace BBG.Web.UI.Apps;

/// <summary>
/// Reads a GitHub Release published by the android-apk workflow: tag "android-{versionCode}", name
/// "BBG Motorrad {version} (build {versionCode})" and the APK attached as <see cref="ApkName"/>.
/// </summary>
public static class GitHubReleases
{
    public const string ApkName = "BBG-Motorrad.apk";
    private const string TagPrefix = "android-";

    /// <summary>The update the release offers, or null when it is not newer than <paramref name="currentVersionCode"/> or not an app release.</summary>
    public static AppUpdate? UpdateFrom(JsonElement release, long currentVersionCode)
    {
        if (BuildOf(release) is not { } latest || latest <= currentVersionCode) return null;

        string? url = null;
        if (release.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == ApkName
                    && asset.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String)
                    url = u.GetString();
            }
        }
        if (string.IsNullOrEmpty(url) || !url.StartsWith("https://", StringComparison.Ordinal)) return null;

        // "BBG Motorrad 1.1 (build 512345)" → "1.1"
        var name = release.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString() ?? "" : "";
        var version = name.Replace("BBG Motorrad", "", StringComparison.Ordinal).Split('(')[0].Trim();
        return new AppUpdate(version.Length > 0 ? version : latest.ToString(CultureInfo.InvariantCulture), url) { Changes = ChangesIn(release) };
    }

    public static long? BuildOf(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object) return null;
        var tag = release.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        return tag is not null && tag.StartsWith(TagPrefix, StringComparison.Ordinal)
            && long.TryParse(tag.AsSpan(TagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var build) ? build : null;
    }

    /// <summary>The "- lines" of the release's text (deploy/whats-new.sh). Releases before 1.14 have none.</summary>
    public static IReadOnlyList<string> ChangesIn(JsonElement release) =>
        release.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String
            ? [.. b.GetString()!.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal)).Select(l => l[2..].Trim()).Where(l => l.Length > 0).Take(8)]
            : [];
}
