using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Contracts.Rides;
using BBG.Registrations.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace BBG.Registrations.Application.IntegrationEvents;

/// <summary>Step 3 of the saga: record the seat decision made by the Rides service.</summary>
public sealed class RideRegistrationConfirmedHandler(
    IRegistrationRepository registrations, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<RideRegistrationConfirmedHandler> logger)
    : IIntegrationEventHandler<RideRegistrationConfirmed>
{
    public async Task HandleAsync(RideRegistrationConfirmed e, CancellationToken cancellationToken)
    {
        var registration = await registrations.GetAsync(e.RegistrationId, cancellationToken);
        if (registration is null)
        {
            logger.LogWarning("Confirmation for unknown registration {RegistrationId}", e.RegistrationId);
            return;
        }

        var result = registration.Confirm(clock.GetUtcNow());
        if (result.IsFailure)
        {
            // e.g. the rider cancelled while the seat was being reserved: the cancellation event already released it.
            logger.LogInformation("Ignoring confirmation for {RegistrationId}: {Code}", e.RegistrationId, result.Error.Code);
            return;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Step 3, when the ride was full: the rider is now in line for a seat.</summary>
public sealed class RideRegistrationWaitlistedHandler(
    IRegistrationRepository registrations, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<RideRegistrationWaitlistedHandler> logger)
    : IIntegrationEventHandler<RideRegistrationWaitlisted>
{
    public async Task HandleAsync(RideRegistrationWaitlisted e, CancellationToken cancellationToken)
    {
        var registration = await registrations.GetAsync(e.RegistrationId, cancellationToken);
        if (registration is null)
        {
            logger.LogWarning("Waitlist place for unknown registration {RegistrationId}", e.RegistrationId);
            return;
        }

        // Fails harmlessly if the rider already cancelled, or a seat freed up and the confirmation got here first.
        if (registration.Waitlist(e.Position, clock.GetUtcNow()).IsSuccess)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}

public sealed class RideRegistrationRejectedHandler(
    IRegistrationRepository registrations, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<RideRegistrationRejectedHandler> logger)
    : IIntegrationEventHandler<RideRegistrationRejected>
{
    public async Task HandleAsync(RideRegistrationRejected e, CancellationToken cancellationToken)
    {
        var registration = await registrations.GetAsync(e.RegistrationId, cancellationToken);
        if (registration is null)
        {
            logger.LogWarning("Rejection for unknown registration {RegistrationId}", e.RegistrationId);
            return;
        }

        if (registration.Reject(e.Reason, clock.GetUtcNow()).IsSuccess)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}

/// <summary>When a ride is called off every active registration for it is cancelled.</summary>
public sealed class RideCancelledHandler(IRegistrationRepository registrations, IUnitOfWork unitOfWork, TimeProvider clock)
    : IIntegrationEventHandler<RideCancelled>
{
    public async Task HandleAsync(RideCancelled e, CancellationToken cancellationToken)
    {
        var active = await registrations.ListActiveForRideAsync(e.RideId, cancellationToken);
        if (active.Count == 0) return;

        var now = clock.GetUtcNow();
        foreach (var registration in active)
        {
            registration.Cancel($"Ride cancelled: {e.Reason}", now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>A captain changed a ride: keep the title and start time riders see in their registrations current.</summary>
public sealed class RideUpdatedHandler(IRegistrationRepository registrations, IUnitOfWork unitOfWork)
    : IIntegrationEventHandler<RideUpdated>
{
    public async Task HandleAsync(RideUpdated e, CancellationToken cancellationToken)
    {
        var active = await registrations.ListActiveForRideAsync(e.RideId, cancellationToken);
        if (active.Count == 0) return;

        foreach (var registration in active)
        {
            registration.RefreshRide(e.Title, e.StartsAt);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
