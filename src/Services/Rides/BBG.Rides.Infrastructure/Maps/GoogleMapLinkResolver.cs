using System.Net;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using Microsoft.Extensions.Logging;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Expands Google Maps share links (maps.app.goo.gl/…) by following their redirects one at a time. Only Google's own
/// hosts are followed, so a pasted link can't make the service fetch anything else. Google's cookie-consent page, if
/// it comes up, carries the real link in its "continue" parameter.
/// </summary>
internal sealed class GoogleMapLinkResolver(HttpClient http, ILogger<GoogleMapLinkResolver> logger) : IMapLinkResolver
{
    public const string HttpClientName = "map-links"; // registered without automatic redirects
    private const int MaxHops = 5;

    public async Task<Uri?> ExpandAsync(Uri shortLink, CancellationToken cancellationToken)
    {
        var current = shortLink;
        try
        {
            for (var hop = 0; hop < MaxHops; hop++)
            {
                if (current.Scheme != Uri.UriSchemeHttps || !MapLinks.IsGoogleHost(current)) return null;
                if (MapLinks.IsGoogleMaps(current)) return current;
                if (current.Host.StartsWith("consent.", StringComparison.OrdinalIgnoreCase))
                    return ContinueLink(current) is { } next && MapLinks.IsGoogleMaps(next) ? next : null;

                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode is < HttpStatusCode.MovedPermanently or > HttpStatusCode.PermanentRedirect || response.Headers.Location is null)
                    return null;
                current = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(current, response.Headers.Location);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not expand a map link.");
        }
        return null;
    }

    private static Uri? ContinueLink(Uri consent)
    {
        foreach (var pair in consent.Query.TrimStart('?').Split('&'))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0] == "continue" && Uri.TryCreate(Uri.UnescapeDataString(kv[1]), UriKind.Absolute, out var next)) return next;
        }
        return null;
    }
}
