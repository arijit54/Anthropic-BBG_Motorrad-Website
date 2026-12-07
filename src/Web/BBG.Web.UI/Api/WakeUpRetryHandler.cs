using System.Net;

namespace BBG.Web.UI.Api;

/// <summary>
/// Rides out a service that is waking up. On a host that puts idle services to sleep (Render's free plan), the first
/// requests after a quiet spell, or after a deploy, fail with 502/503/504 or no answer at all for a minute or two
/// while the service starts. Reads (GET and HEAD) are retried with a growing pause until it answers, so the visitor
/// sees the page's loading state rather than an error. Writes are never repeated: a form shows the error and the
/// rider decides whether to send it again.
/// </summary>
public sealed class WakeUpRetryHandler(TimeSpan? budget = null, Func<int, TimeSpan>? pause = null) : DelegatingHandler
{
    /// <summary>A cold start on the free plan is usually about a minute; give it a good margin.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(150);

    private readonly TimeSpan _budget = budget ?? DefaultBudget;
    private readonly Func<int, TimeSpan> _pause = pause ?? (attempt => TimeSpan.FromSeconds(Math.Min(2 * attempt, 10)));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var deadline = DateTimeOffset.UtcNow + _budget;
        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage? response = null;
            try
            {
                response = await base.SendAsync(request, cancellationToken);
                if (!IsWakingUp(response.StatusCode)) return response;
            }
            catch (HttpRequestException)
            {
                // No answer at all (the host's edge dropped the connection): the same as "still waking".
            }

            var pause = _pause(attempt);
            if (DateTimeOffset.UtcNow + pause >= deadline)
            {
                // Out of patience: hand back the last answer so the page can say what happened.
                // A read that never got an answer becomes "unavailable", so pages show a message instead of failing.
                return response ?? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request };
            }

            response?.Dispose();
            await Task.Delay(pause, cancellationToken);
        }
    }

    public static bool IsWakingUp(HttpStatusCode status) =>
        status is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
}
