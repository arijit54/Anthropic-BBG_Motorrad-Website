using System.Text.Json;
using BBG.Web.UI.Apps;

namespace BBG.Web.UI.UnitTests;

public sealed class AppReleaseTests
{
    private static JsonElement Release(string tag, string name = "BBG Motorrad 1.2 (build 500000)", string asset = "BBG-Motorrad.apk",
        string url = "https://github.com/o/r/releases/download/android-500000/BBG-Motorrad.apk") =>
        JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            tag_name = tag,
            name,
            assets = new[] { new { name = "notes.txt", browser_download_url = "https://x/notes.txt" }, new { name = asset, browser_download_url = url } },
        })).RootElement;

    [Fact]
    public void A_newer_release_is_an_update_with_its_version_and_apk()
    {
        var update = GitHubReleases.UpdateFrom(Release("android-500000"), 400000);

        Assert.NotNull(update);
        Assert.Equal("1.2", update.Version);
        Assert.Equal("https://github.com/o/r/releases/download/android-500000/BBG-Motorrad.apk", update.DownloadUrl);
    }

    [Fact]
    public void The_changes_come_from_the_release_text()
    {
        var release = JsonDocument.Parse("""{"tag_name":"android-7","body":"- Shorter ride page\r\n- Two\r\n\r\n**Install:** open this page"}""").RootElement;
        Assert.Equal(["Shorter ride page", "Two"], GitHubReleases.ChangesIn(release));
        Assert.Equal(7, GitHubReleases.BuildOf(release));
        Assert.Empty(GitHubReleases.ChangesIn(Release("android-7")));
    }

    [Theory]
    [InlineData(500000)] // the same build
    [InlineData(600000)] // a newer build than the release (e.g. a local one)
    public void The_running_build_or_a_newer_one_needs_no_update(long current) =>
        Assert.Null(GitHubReleases.UpdateFrom(Release("android-500000"), current));

    [Theory]
    [InlineData("v1.2")]
    [InlineData("android-")]
    [InlineData("android-12x")]
    [InlineData("android--5")]
    public void Other_tags_are_not_app_releases(string tag) =>
        Assert.Null(GitHubReleases.UpdateFrom(Release(tag), 1));

    [Fact]
    public void A_release_without_the_apk_is_ignored() =>
        Assert.Null(GitHubReleases.UpdateFrom(Release("android-500000", asset: "other.apk"), 1));

    [Fact]
    public void Only_https_downloads_are_offered() =>
        Assert.Null(GitHubReleases.UpdateFrom(Release("android-500000", url: "http://example.com/BBG-Motorrad.apk"), 1));

    [Fact]
    public void Without_a_version_in_the_name_the_build_number_is_shown() =>
        Assert.Equal("500000", GitHubReleases.UpdateFrom(Release("android-500000", name: ""), 1)!.Version);

    [Fact]
    public void The_qr_code_is_an_svg_with_a_white_background()
    {
        var svg = QrSvg.For("https://bbgmotorrad.onrender.com/app");

        Assert.StartsWith("<svg", svg);
        Assert.Contains("fill=\"#fff\"", svg);
        Assert.Contains("h1v1h-1z", svg);
    }
}
