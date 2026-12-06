using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Rides;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

public sealed record CancelRideCommand(Guid RideId, string Reason) : ICommand;

internal sealed class CancelRideHandler(IRideRepository rides, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork)
    : ICommandHandler<CancelRideCommand>
{
    public async Task<Result> HandleAsync(CancelRideCommand command, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(command.RideId, cancellationToken);
        if (ride is null) return RideErrors.NotFound;
        if (ride.Status == RideStatus.Cancelled) return Result.Success();

        var result = ride.Cancel(command.Reason);
        if (result.IsFailure) return result;

        outbox.Enqueue(new RideCancelled(
            ride.Id, ride.Title, ride.StartsAt, ride.CancellationReason!,
            ride.Reservations.Select(r => r.MemberId).ToList()));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
