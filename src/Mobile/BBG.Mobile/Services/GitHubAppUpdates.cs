using System.Net.Http.Headers;
using System.Text.Json;
using BBG.Web.UI.Apps;

namespace BBG.Mobile.Services;

/// <summary>
/// Checks the repository's latest GitHub Release (published by the android-apk workflow) once per start.
/// Its tag is "android-{versionCode}": newer than this app's version code means an update is waiting.
/// Builds without -p:UpdateRepository=owner/name (local and Play Store builds) never check.
/// </summary>
internal sealed class GitHubAppUpdates : IAppUpdates
{
    private readonly Lazy<Task<AppUpdate?>> _check = new(LatestAsync);

    public bool IsApp => true;

    public Task<AppUpdate?> CheckAsync(CancellationToken cancellationToken = default) => _check.Value.WaitAsync(cancellationToken);

    private static async Task<AppUpdate?> LatestAsync()
    {
        var repository = MauiProgram.BuildSetting("UpdateRepository");
        if (repository is null || !OperatingSystem.IsAndroid() || !long.TryParse(AppInfo.Current.BuildString, out var current)) return null;

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BBG-Motorrad-App", AppInfo.Current.VersionString));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.GetAsync($"https://api.github.com/repos/{repository}/releases/latest");
            if (!response.IsSuccessStatusCode) return null;

            using var release = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            return GitHubReleases.UpdateFrom(release.RootElement, current);
        }
        catch (Exception)
        {
            return null; // offline or GitHub unreachable: try again next start
        }
    }
}
