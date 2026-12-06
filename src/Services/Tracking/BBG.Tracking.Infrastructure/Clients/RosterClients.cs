using System.Net;
using System.Net.Http.Json;
using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Domain;
using Microsoft.Extensions.Logging;
using Polly;

namespace BBG.Tracking.Infrastructure.Clients;

internal sealed record RideFacts(Guid Id, string Title, DateTimeOffset StartsAt, string Status, Guid CaptainId);

internal interface IRidesClient
{
    /// <returns>A null value when the ride does not exist.</returns>
    Task<Result<RideFacts?>> GetAsync(Guid rideId, CancellationToken cancellationToken);
}

internal interface IRegistrationsClient
{
    Task<Result<IReadOnlyList<Guid>>> ListConfirmedRidersAsync(Guid rideId, CancellationToken cancellationToken);
}

/// <summary>REST adapter for the Rides service.</summary>
internal sealed class RidesRestClient(HttpClient http, ILogger<RidesRestClient> logger) : IRidesClient
{
    public async Task<Result<RideFacts?>> GetAsync(Guid rideId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync($"internal/rides/{rideId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return Result<RideFacts?>.Success(null);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<RideFacts>(cancellationToken) ?? throw new HttpRequestException("Empty response body.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Rides service call failed for ride {RideId}", rideId);
            return TrackingErrors.DependencyUnavailable("rides");
        }
    }
}

/// <summary>REST adapter for the Registrations service.</summary>
internal sealed class RegistrationsRestClient(HttpClient http, ILogger<RegistrationsRestClient> logger) : IRegistrationsClient
{
    public async Task<Result<IReadOnlyList<Guid>>> ListConfirmedRidersAsync(Guid rideId, CancellationToken cancellationToken)
    {
        try
        {
            var riders = await http.GetFromJsonAsync<List<Guid>>($"internal/registrations/rides/{rideId}/confirmed-members", cancellationToken);
            return riders ?? throw new HttpRequestException("Empty response body.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Registrations service call failed for ride {RideId}", rideId);
            return TrackingErrors.DependencyUnavailable("registrations");
        }
    }
}
