using System.Net;
using BBG.Notifications.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.Notifications.Infrastructure.Clients;

public sealed class AppReleaseOptions
{
    public const string SectionName = "AppReleases";
    /// <summary>The GitHub repository whose releases carry the app, as owner/name. Empty: releases are never announced.</summary>
    public string Repository { get; set; } = string.Empty;
}

/// <summary>
/// Asks GitHub whether the release's APK exists: its download address redirects to the file, or answers 404. Unlike
/// GitHub's API this has no hourly limit shared with everyone on the same Azure address. Redirects are not followed.
/// </summary>
internal sealed class GitHubAppReleaseSource(HttpClient http, IOptions<AppReleaseOptions> options) : IAppReleaseSource
{
    public async Task<bool> IsPublishedAsync(long build, CancellationToken cancellationToken)
    {
        var repository = options.Value.Repository;
        if (string.IsNullOrWhiteSpace(repository)) return false;
        using var request = new HttpRequestMessage(HttpMethod.Head, $"https://github.com/{repository}/releases/download/android-{build}/BBG-Motorrad.apk");
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.StatusCode is HttpStatusCode.Found or HttpStatusCode.OK;
        }
        catch (HttpRequestException)
        {
            return false; // the workflow asks again
        }
    }
}
