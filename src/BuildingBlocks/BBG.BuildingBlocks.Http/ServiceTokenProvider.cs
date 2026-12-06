using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.Http;

public interface IServiceTokenProvider
{
    ValueTask<string> GetTokenAsync(CancellationToken cancellationToken);
}

/// <summary>Fetches and caches a client-credentials token until shortly before it expires.</summary>
internal sealed class ServiceTokenProvider(IHttpClientFactory httpClientFactory, IOptions<ServiceAuthOptions> options, TimeProvider clock) : IServiceTokenProvider
{
    public const string HttpClientName = "bbg-service-token";

    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    public async ValueTask<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_token is not null && clock.GetUtcNow() < _expiresAt - RefreshMargin) return _token;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_token is not null && clock.GetUtcNow() < _expiresAt - RefreshMargin) return _token;

            var o = options.Value;
            var http = httpClientFactory.CreateClient(HttpClientName);
            using var response = await http.PostAsJsonAsync(o.TokenEndpoint, new { o.ClientId, o.ClientSecret }, cancellationToken);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken)
                       ?? throw new InvalidOperationException("Empty token response.");

            _token = body.AccessToken;
            _expiresAt = body.ExpiresAt;
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);
}
