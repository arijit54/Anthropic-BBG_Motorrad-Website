using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Http;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.Extensions.Logging;

namespace BBG.Identity.Infrastructure.Erasure;

/// <summary>
/// Account deletion over REST: each service's internal DELETE .../members/{id}, one after another. Members
/// goes last, so the rider's name stays available to the others until they are done.
/// </summary>
internal sealed class ServiceDataErasure(IHttpClientFactory clients, ILogger<ServiceDataErasure> logger) : IMemberDataErasure
{
    /// <summary>Service name (as in the "Services" configuration) and its erasure path.</summary>
    public static readonly IReadOnlyList<(string Service, string Path)> Targets =
    [
        ("Registrations", "internal/registrations/members/{0}"),
        ("Gear", "internal/gear/members/{0}"),
        ("Community", "internal/community/members/{0}"),
        ("Tracking", "internal/tracking/members/{0}"),
        ("Notifications", "internal/notifications/members/{0}"),
        ("Members", "internal/members/{0}")
    ];

    public async Task<Result> EraseEverywhereAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await WakeAllAsync(cancellationToken);
        foreach (var (service, path) in Targets)
        {
            try
            {
                var client = clients.CreateClient(service);
                if (client.BaseAddress is null)
                {
                    logger.LogError("Account deletion needs Services:{Service} in Identity's configuration", service);
                    return IdentityErrors.ErasureIncomplete;
                }
                using var response = await client.DeleteAsync(string.Format(path, memberId), cancellationToken);
                if (response.IsSuccessStatusCode) continue;
                logger.LogWarning("Erasing member {MemberId} in {Service} failed with {Status}", memberId, service, (int)response.StatusCode);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or Polly.CircuitBreaker.BrokenCircuitException or Polly.Timeout.TimeoutRejectedException)
            {
                logger.LogWarning(e, "Erasing member {MemberId} in {Service} failed", memberId, service);
            }
            return IdentityErrors.ErasureIncomplete;
        }
        return Result.Success();
    }

    /// <summary>
    /// On hosts that stop idle services each one can take most of a minute to start. Waking them together keeps the
    /// whole erasure within the time the browser waits. Best effort: the erasure itself reports any that stay away.
    /// </summary>
    private async Task WakeAllAsync(CancellationToken cancellationToken) =>
        await Task.WhenAll(Targets.Select(async target =>
        {
            try
            {
                var client = clients.CreateClient(target.Service);
                if (client.BaseAddress is null) return;
                using var _ = await client.GetAsync("health/live", cancellationToken);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or Polly.CircuitBreaker.BrokenCircuitException or Polly.Timeout.TimeoutRejectedException)
            {
                logger.LogDebug(e, "{Service} did not wake up", target.Service);
            }
        }));
}

/// <summary>
/// Identity issues service tokens itself, so its own calls to other services sign one in-process instead
/// of asking its own token endpoint over HTTP.
/// </summary>
internal sealed class SelfIssuedServiceTokens(ITokenIssuer issuer, TimeProvider clock) : IServiceTokenProvider
{
    public const string ClientId = "identity-service";
    private AccessToken? _current;

    public ValueTask<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_current is not { } token || clock.GetUtcNow() > token.ExpiresAt - TimeSpan.FromMinutes(1))
        {
            _current = token = issuer.IssueForService(ClientId);
        }
        return ValueTask.FromResult(token.Token);
    }
}
