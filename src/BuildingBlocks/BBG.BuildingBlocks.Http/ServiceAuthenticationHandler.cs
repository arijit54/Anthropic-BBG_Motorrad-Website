using System.Net.Http.Headers;

namespace BBG.BuildingBlocks.Http;

/// <summary>Attaches this service's machine token to every outgoing internal REST call.</summary>
internal sealed class ServiceAuthenticationHandler(IServiceTokenProvider tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetTokenAsync(cancellationToken));
        return await base.SendAsync(request, cancellationToken);
    }
}
