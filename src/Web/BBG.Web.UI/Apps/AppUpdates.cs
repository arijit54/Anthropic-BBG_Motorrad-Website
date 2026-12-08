namespace BBG.Web.UI.Apps;

/// <summary>A newer version of the app than the one running, and where to download it.</summary>
public sealed record AppUpdate(string Version, string DownloadUrl);

/// <summary>
/// The app is installed from an APK (not a store), so nothing updates it by itself: the app asks where its
/// releases are published whether there is a newer one. The website has nothing to update.
/// </summary>
public interface IAppUpdates
{
    /// <summary>True in the installed app, false on the website.</summary>
    bool IsApp { get; }

    /// <summary>A newer release, or null when this is the latest (or it couldn't be checked).</summary>
    Task<AppUpdate?> CheckAsync(CancellationToken cancellationToken = default);
}

internal sealed class NoAppUpdates : IAppUpdates
{
    public bool IsApp => false;
    public Task<AppUpdate?> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult<AppUpdate?>(null);
}

/// <summary>
/// Where the website sends riders for the Android app: the "Get the app" page and the footer link.
/// The website reads it from "AppDownload" in its appsettings.json (ANDROID_APP_URL in deploy/render/build-website.sh).
/// </summary>
public sealed class AppDownloadOption
{
    /// <summary>The APK's address, e.g. a GitHub "latest release" download link. Null hides the download.</summary>
    public string? AndroidUrl { get; set; }

    /// <summary>The page listing every release with its notes, when there is one.</summary>
    public string? ReleasesUrl { get; set; }
}
