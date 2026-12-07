using System.Net;
using System.Net.Http.Json;

namespace BBG.Web.UI.Api;

/// <summary>Outcome of a gateway call: a value, or a human-readable error taken from the RFC 7807 problem body.</summary>
public sealed record ApiResult<T>(T? Value, string? Error, HttpStatusCode Status)
{
    public bool IsSuccess => Error is null;
}

public sealed record ApiResult(string? Error, HttpStatusCode Status)
{
    public bool IsSuccess => Error is null;
}

internal static class ApiResponseReader
{
    private sealed record Problem(string? Title, string? Detail);

    public static async Task<ApiResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<T>(ct);
            return new ApiResult<T>(value, null, response.StatusCode);
        }

        return new ApiResult<T>(default, await ErrorAsync(response, ct), response.StatusCode);
    }

    public static async Task<ApiResult> ReadAsync(HttpResponseMessage response, CancellationToken ct) =>
        response.IsSuccessStatusCode
            ? new ApiResult(null, response.StatusCode)
            : new ApiResult(await ErrorAsync(response, ct), response.StatusCode);

    private static async Task<string> ErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized) return "Please sign in to continue.";
        if (response.StatusCode == HttpStatusCode.TooManyRequests) return "Too many requests. Please wait a moment.";
        if (WakeUpRetryHandler.IsWakingUp(response.StatusCode))
            return "The club's servers are still waking up. Please try again in a minute.";
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Problem>(ct);
            return problem?.Detail ?? problem?.Title ?? $"Request failed ({(int)response.StatusCode}).";
        }
        catch
        {
            return $"Request failed ({(int)response.StatusCode}).";
        }
    }
}
