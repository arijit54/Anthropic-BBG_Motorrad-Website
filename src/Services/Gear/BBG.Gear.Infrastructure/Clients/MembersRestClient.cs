using System.Net;
using System.Net.Http.Json;
using BBG.BuildingBlocks.Common.Results;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Domain;
using Microsoft.Extensions.Logging;
using Polly;

namespace BBG.Gear.Infrastructure.Clients;

/// <summary>The rider's name and phone number from their profile (Members service, internal REST).</summary>
internal sealed class MembersRestClient(HttpClient http, ILogger<MembersRestClient> logger) : IMemberDirectory
{
    private sealed record ContactResponse(Guid Id, string FullName, string Email, string PhoneNumber);

    public async Task<Result<RiderContact?>> GetContactAsync(Guid memberId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync($"internal/members/{memberId}/contact", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return Result<RiderContact?>.Success(null);
            response.EnsureSuccessStatusCode();
            var contact = await response.Content.ReadFromJsonAsync<ContactResponse>(cancellationToken);
            return Result<RiderContact?>.Success(contact is null ? null : new RiderContact(contact.FullName, contact.PhoneNumber));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Members service call failed for member {MemberId}", memberId);
            return Result<RiderContact?>.Failure(GearErrors.DependencyUnavailable("members"));
        }
    }
}
