using System.Net;
using System.Net.Http.Json;
using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;
using Microsoft.Extensions.Logging;
using Polly;

namespace BBG.Registrations.Infrastructure.Clients;

/// <summary>REST adapter for the Rides service. Translates transport failures into an Unavailable error.</summary>
internal sealed class RidesRestClient(HttpClient http, ILogger<RidesRestClient> logger) : IRideCatalog
{
    private sealed record RideResponse(Guid Id, string Title, DateTimeOffset StartsAt, string Status, int SeatsAvailable, Guid CaptainId);

    public async Task<Result<RideSnapshot?>> FindRideAsync(Guid rideId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync($"internal/rides/{rideId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return Result<RideSnapshot?>.Success(null);
            response.EnsureSuccessStatusCode();

            var ride = await response.Content.ReadFromJsonAsync<RideResponse>(cancellationToken)
                       ?? throw new HttpRequestException("Empty response body.");
            return new RideSnapshot(ride.Id, ride.Title, ride.StartsAt, ride.Status == "Scheduled", ride.SeatsAvailable, ride.CaptainId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Rides service call failed for ride {RideId}", rideId);
            return RegistrationErrors.DependencyUnavailable("rides");
        }
    }
}
