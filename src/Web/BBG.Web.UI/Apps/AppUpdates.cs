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
    /// <param name="refresh">Ask again, instead of using the answer from when the app started.</param>
    Task<AppUpdate?> CheckAsync(bool refresh = false, CancellationToken cancellationToken = default);

    /// <summary>True when the app can download and install an update itself; otherwise riders download the APK.</summary>
    bool CanInstall { get; }

    /// <summary>
    /// Downloads the update, reporting progress from 0 to 1, then hands it to the system to install. Android asks
    /// the rider to confirm (unless it allows the app to update itself) and closes the app while it installs.
    /// Completes when the system has finished with it: <see cref="UpdateInstallOutcome.Installing"/> means the
    /// app is about to be replaced.
    /// </summary>
    Task<UpdateInstallResult> InstallAsync(AppUpdate update, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
}

public enum UpdateInstallOutcome { Installing, Cancelled, Failed }

public sealed record UpdateInstallResult(UpdateInstallOutcome Outcome, string? Error = null)
{
    public static readonly UpdateInstallResult Installing = new(UpdateInstallOutcome.Installing);
    public static readonly UpdateInstallResult Cancelled = new(UpdateInstallOutcome.Cancelled);
    public static UpdateInstallResult Failed(string error) => new(UpdateInstallOutcome.Failed, error);
}

internal sealed class NoAppUpdates : IAppUpdates
{
    public bool IsApp => false;
    public bool CanInstall => false;
    public Task<AppUpdate?> CheckAsync(bool refresh = false, CancellationToken cancellationToken = default) => Task.FromResult<AppUpdate?>(null);
    public Task<UpdateInstallResult> InstallAsync(AppUpdate update, IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(UpdateInstallResult.Failed("Updates are installed from the app."));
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
