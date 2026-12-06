using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Rides;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

public sealed record ScheduleRideCommand(RideDetails Details, IReadOnlyList<RouteStopDto> Stops, Guid CaptainId) : ICommand<Guid>;

internal sealed class ScheduleRideHandler(
    IRideRepository rides, IRoutePlanning planning, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ScheduleRideCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(ScheduleRideCommand command, CancellationToken cancellationToken)
    {
        // The distance is always measured here from the stops, never taken from the client.
        var planned = await planning.PlanAsync(command.Stops, cancellationToken);
        if (planned.IsFailure) return planned.Error;

        var ride = Ride.Schedule(command.Details, planned.Value.Route, command.CaptainId, clock.GetUtcNow());
        if (ride.IsFailure) return ride.Error;

        var r = ride.Value;
        rides.Add(r);
        outbox.Enqueue(new RideScheduled(r.Id, r.Title, r.StartsAt, r.MeetingPoint, r.Destination));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return r.Id;
    }
}
