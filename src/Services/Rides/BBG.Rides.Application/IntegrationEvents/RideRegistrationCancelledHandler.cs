using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Rides.Application.Abstractions;

namespace BBG.Rides.Application.IntegrationEvents;

/// <summary>Compensating action: a member withdrew, so free their seat (idempotent).</summary>
public sealed class RideRegistrationCancelledHandler(IRideRepository rides, IUnitOfWork unitOfWork)
    : IIntegrationEventHandler<RideRegistrationCancelled>
{
    public async Task HandleAsync(RideRegistrationCancelled e, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(e.RideId, cancellationToken);
        if (ride is not null && ride.ReleaseSeat(e.RegistrationId))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
