using System.Net.Http.Headers;
using System.Text.Json;
using BBG.Web.UI.Apps;

namespace BBG.Mobile.Services;

/// <summary>
/// Checks the repository's latest GitHub Release (published by the android-apk workflow) once per start, and again when a rider
/// opens the inbox or taps the "Update available" notification.
/// Its tag is "android-{versionCode}": newer than this app's version code means an update is waiting.
/// Builds without -p:UpdateRepository=owner/name (local and Play Store builds) never check.
/// </summary>
internal sealed class GitHubAppUpdates : IAppUpdates
{
    private Task<UpdateCheck>? _check;
    private AppUpdate? _known; // found earlier in this visit; stays when a later check has no signal

    public bool IsApp => true;

    public string? CurrentVersion => $"{AppInfo.Current.VersionString} (build {AppInfo.Current.BuildString})";

#if ANDROID
    public bool CanInstall { get; } = MauiProgram.BuildSetting("UpdateRepository") is not null && Platforms.Android.Updates.ApkInstaller.Supported;
#else
    public bool CanInstall => false;
#endif

    public async Task<UpdateInstallResult> InstallAsync(AppUpdate update, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
#if ANDROID
        if (!CanInstall) return UpdateInstallResult.Failed("this build can't install updates itself.");
        if (!update.DownloadUrl.StartsWith("https://", StringComparison.Ordinal)) return UpdateInstallResult.Failed("the download address isn't secure.");

        // GitHub redirects the release asset to its download servers; the timeout covers a slow mobile connection.
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BBG-Motorrad-App", AppInfo.Current.VersionString));
        using var response = await http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) return UpdateInstallResult.Failed($"the download failed ({(int)response.StatusCode}). Try again later.");

        await using var apk = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await Platforms.Android.Updates.ApkInstaller.InstallAsync(apk, response.Content.Headers.ContentLength, progress, cancellationToken);
#else
        await Task.CompletedTask;
        return UpdateInstallResult.Failed("updates come from the store on this device.");
#endif
    }

    public async Task<AppUpdate?> CheckAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        if (refresh || _check is null) _check = LatestAsync();
        return (await _check.WaitAsync(cancellationToken)).Update;
    }

    public Task<UpdateCheck> CheckNowAsync(CancellationToken cancellationToken = default) => (_check = LatestAsync()).WaitAsync(cancellationToken);

    private async Task<UpdateCheck> LatestAsync()
    {
        var repository = MauiProgram.BuildSetting("UpdateRepository");
        if (repository is null || !OperatingSystem.IsAndroid() || !long.TryParse(AppInfo.Current.BuildString, out var current)) return new(null, false, []);

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BBG-Motorrad-App", AppInfo.Current.VersionString));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.GetAsync($"https://api.github.com/repos/{repository}/releases/latest");
            if (!response.IsSuccessStatusCode) return new(_known, false, []);

            using var release = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            _known = GitHubReleases.UpdateFrom(release.RootElement, current);
            return new(_known, true, GitHubReleases.BuildOf(release.RootElement) == current ? GitHubReleases.ChangesIn(release.RootElement) : []);
        }
        catch (Exception)
        {
            return new(_known, false, []); // offline or GitHub unreachable: try again next time
        }
    }
}
