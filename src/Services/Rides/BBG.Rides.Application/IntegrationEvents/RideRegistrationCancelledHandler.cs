using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.IntegrationEvents;

/// <summary>
/// Compensating action: a member withdrew, so free their seat (idempotent). The seat goes straight to the next
/// rider on the waitlist, whose confirmation is committed with it through the outbox.
/// </summary>
public sealed class RideRegistrationCancelledHandler(
    IRideRepository rides, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : IIntegrationEventHandler<RideRegistrationCancelled>
{
    public async Task HandleAsync(RideRegistrationCancelled e, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(e.RideId, cancellationToken);
        if (ride is null || !ride.ReleaseSeat(e.RegistrationId)) return;

        WaitlistPromotion.Promote(ride, outbox, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Moves waitlisted riders into free seats and tells each of them.</summary>
public static class WaitlistPromotion
{
    public static int Promote(Ride ride, IIntegrationEventOutbox outbox, DateTimeOffset now)
    {
        var promoted = ride.PromoteWaitlisted(now);
        foreach (var entry in promoted)
        {
            outbox.Enqueue(new RideRegistrationConfirmed(entry.RegistrationId, ride.Id, entry.MemberId, ride.Title, ride.StartsAt));
        }
        return promoted.Count;
    }
}
