using System.Collections.Concurrent;
using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Tracking.Infrastructure.Clients;

public sealed class RosterCacheOptions
{
    public const string SectionName = "RosterCache";

    /// <summary>How long a roster is used without asking Rides and Registrations again (positions arrive every few seconds).</summary>
    public TimeSpan FreshFor { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a roster may still be used when those services are unreachable. Riders who could
    /// open the live map a moment ago must still be able to raise SOS if Registrations goes down.
    /// </summary>
    public TimeSpan UsableWhenUnavailableFor { get; set; } = TimeSpan.FromHours(12);
}

/// <summary>Process-wide store of recently fetched rosters.</summary>
internal sealed class RosterCache
{
    public ConcurrentDictionary<Guid, (RideRoster? Roster, DateTimeOffset FetchedAt)> Entries { get; } = new();
}

/// <summary>
/// Builds a ride's roster from two REST calls (Rides: ride and leader; Registrations: confirmed
/// riders), cached briefly and served stale when either service is unavailable.
/// </summary>
internal sealed class RideRosterProvider(
    IRidesClient rides, IRegistrationsClient registrations, RosterCache cache,
    IOptions<RosterCacheOptions> options, TimeProvider clock, ILogger<RideRosterProvider> logger) : IRideRosterProvider
{
    public async Task<Result<RideRoster?>> GetAsync(Guid rideId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var cached = cache.Entries.TryGetValue(rideId, out var entry);
        if (cached && now - entry.FetchedAt < options.Value.FreshFor) return entry.Roster;

        var fetched = await FetchAsync(rideId, cancellationToken);
        if (fetched.IsSuccess)
        {
            cache.Entries[rideId] = (fetched.Value, now);
            return fetched;
        }

        if (cached && fetched.Error.Type == ErrorType.Unavailable && now - entry.FetchedAt < options.Value.UsableWhenUnavailableFor)
        {
            logger.LogWarning("Using the roster of ride {RideId} from {FetchedAt}: {Error}", rideId, entry.FetchedAt, fetched.Error.Message);
            return entry.Roster;
        }

        return fetched;
    }

    private async Task<Result<RideRoster?>> FetchAsync(Guid rideId, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(rideId, cancellationToken);
        if (ride.IsFailure) return ride.Error;
        if (ride.Value is not { } r) return Result<RideRoster?>.Success(null);

        var riders = await registrations.ListConfirmedRidersAsync(rideId, cancellationToken);
        if (riders.IsFailure) return riders.Error;

        return new RideRoster(r.Id, r.Title, r.StartsAt, r.Status == "Scheduled", r.CaptainId, riders.Value.ToHashSet());
    }
}
