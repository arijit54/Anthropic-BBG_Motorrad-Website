using System.Net.Http.Headers;

namespace BBG.Web.UI.Auth;

internal sealed class BearerTokenHandler(ITokenStore tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? token;
        try { token = await tokens.GetAsync(); }
        catch (Exception) { token = null; } // an unreadable token store: the request goes out signed out
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
