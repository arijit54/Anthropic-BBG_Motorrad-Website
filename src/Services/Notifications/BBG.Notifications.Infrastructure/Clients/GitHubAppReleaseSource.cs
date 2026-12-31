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

    public async Task<string?> GetNotesAsync(long build, CancellationToken cancellationToken)
    {
        try
        {
            // One redirect, to GitHub's file server.
            using var response = await http.GetAsync($"https://github.com/{options.Value.Repository}/releases/download/android-{build}/whats-new.txt", cancellationToken);
            if (response.StatusCode != HttpStatusCode.Found || response.Headers.Location is not { Scheme: "https" } file
                || !file.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)) return null;
            using var notes = await http.GetAsync(file, cancellationToken);
            return notes.IsSuccessStatusCode ? await notes.Content.ReadAsStringAsync(cancellationToken) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null; // the news matters more than its details
        }
    }
}
