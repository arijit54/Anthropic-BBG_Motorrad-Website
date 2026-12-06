using System.Net;
using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;
using Microsoft.Extensions.Logging;
using Polly;

namespace BBG.Registrations.Infrastructure.Clients;

internal sealed class MembersRestClient(HttpClient http, ILogger<MembersRestClient> logger) : IMemberDirectory
{
    public async Task<Result<bool>> HasProfileAsync(Guid memberId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync($"internal/members/{memberId}/contact", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return false;
            response.EnsureSuccessStatusCode();
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Members service call failed for member {MemberId}", memberId);
            return RegistrationErrors.DependencyUnavailable("members");
        }
    }
}
