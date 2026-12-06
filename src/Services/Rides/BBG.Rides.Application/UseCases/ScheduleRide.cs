using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Rides;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

public sealed record ScheduleRideCommand(RideDetails Details, Guid CaptainId) : ICommand<Guid>;

internal sealed class ScheduleRideHandler(IRideRepository rides, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ScheduleRideCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(ScheduleRideCommand command, CancellationToken cancellationToken)
    {
        var ride = Ride.Schedule(command.Details, command.CaptainId, clock.GetUtcNow());
        if (ride.IsFailure) return ride.Error;

        var r = ride.Value;
        rides.Add(r);
        outbox.Enqueue(new RideScheduled(r.Id, r.Title, r.StartsAt, r.MeetingPoint, r.Destination));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return r.Id;
    }
}
