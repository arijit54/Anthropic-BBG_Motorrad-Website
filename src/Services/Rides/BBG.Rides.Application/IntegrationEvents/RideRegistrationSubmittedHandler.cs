using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;
using Microsoft.Extensions.Logging;

namespace BBG.Rides.Application.IntegrationEvents;

/// <summary>
/// Step 2 of the registration saga (choreography): try to reserve a seat and answer with
/// Confirmed, Waitlisted or Rejected. The seat and the reply are committed atomically via the outbox.
/// </summary>
public sealed class RideRegistrationSubmittedHandler(
    IRideRepository rides,
    IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<RideRegistrationSubmittedHandler> logger) : IIntegrationEventHandler<RideRegistrationSubmitted>
{
    public async Task HandleAsync(RideRegistrationSubmitted e, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(e.RideId, cancellationToken);
        if (ride is null)
        {
            outbox.Enqueue(new RideRegistrationRejected(e.RegistrationId, e.RideId, e.MemberId, string.Empty, RideErrors.NotFound.Message));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        var result = ride.ReserveSeat(e.RegistrationId, e.MemberId, clock.GetUtcNow());
        if (result.IsSuccess && result.Value.OnWaitlist)
        {
            outbox.Enqueue(new RideRegistrationWaitlisted(e.RegistrationId, ride.Id, e.MemberId, ride.Title, ride.StartsAt, result.Value.Position));
        }
        else if (result.IsSuccess)
        {
            outbox.Enqueue(new RideRegistrationConfirmed(e.RegistrationId, ride.Id, e.MemberId, ride.Title, ride.StartsAt));
        }
        else
        {
            logger.LogInformation("Registration {RegistrationId} rejected: {Reason}", e.RegistrationId, result.Error.Code);
            outbox.Enqueue(new RideRegistrationRejected(e.RegistrationId, ride.Id, e.MemberId, ride.Title, result.Error.Message));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
