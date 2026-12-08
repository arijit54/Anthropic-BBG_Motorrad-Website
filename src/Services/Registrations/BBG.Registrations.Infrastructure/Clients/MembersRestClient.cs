using System.Net;
using System.Net.Http.Json;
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

    public async Task<Result<IReadOnlyList<RiderContact>>> GetRidersAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0) return Result<IReadOnlyList<RiderContact>>.Success([]);
        try
        {
            using var response = await http.PostAsJsonAsync("internal/members/roster", new { memberIds }, cancellationToken);
            response.EnsureSuccessStatusCode();
            var riders = await response.Content.ReadFromJsonAsync<List<RiderContact>>(cancellationToken) ?? [];
            return riders;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Members service call failed for {Count} riders", memberIds.Count);
            return RegistrationErrors.DependencyUnavailable("members");
        }
    }
}
