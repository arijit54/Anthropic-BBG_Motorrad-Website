using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Rides;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.IntegrationEvents;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

public sealed record UpdateRideCommand(Guid RideId, RideDetails Details, IReadOnlyList<RouteStopDto> Stops) : ICommand;

internal sealed class UpdateRideHandler(
    IRideRepository rides, IRoutePlanning planning, IIntegrationEventOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<UpdateRideCommand>
{
    public async Task<Result> HandleAsync(UpdateRideCommand command, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(command.RideId, cancellationToken);
        if (ride is null) return RideErrors.NotFound;

        var route = SamePositions(ride, command.Stops)
            ? KeepMeasuredRoute(ride, command.Stops)
            : null;
        if (route is null)
        {
            var planned = await planning.PlanAsync(command.Stops, cancellationToken);
            if (planned.IsFailure) return planned.Error;
            route = planned.Value.Route;
        }

        var now = clock.GetUtcNow();
        var updated = ride.Update(command.Details, route, now);
        if (updated.IsFailure) return updated.Error;
        if (updated.Value == RideChanges.None) return Result.Success();

        // Everyone affected hears about the change, including riders still waiting; then extra seats go to the waitlist.
        outbox.Enqueue(new RideUpdated(
            ride.Id, ride.Title, ride.StartsAt, ride.MeetingPoint, ride.Destination, ride.DistanceKm,
            Describe(updated.Value), ride.RiderIds));
        WaitlistPromotion.Promote(ride, outbox, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// When only names or kinds (or nothing) changed on the route, keep the measured distance and line instead of asking
    /// the router again, so an outage can't turn a road distance into a straight-line one.
    /// </summary>
    private static bool SamePositions(Ride ride, IReadOnlyList<RouteStopDto>? stops) =>
        stops is not null && ride.RouteSource != RouteSource.Manual && ride.Stops.Count == stops.Count &&
        ride.Stops.Zip(stops).All(p =>
            Math.Abs(p.First.Latitude - p.Second.Latitude) < 0.000006 && Math.Abs(p.First.Longitude - p.Second.Longitude) < 0.000006);

    private static RideRoute? KeepMeasuredRoute(Ride ride, IReadOnlyList<RouteStopDto> stops)
    {
        var renamed = new List<RouteStop>(stops.Count);
        foreach (var (old, input) in ride.Stops.Zip(stops))
        {
            var stop = RouteStop.Create(input.Name, old.Latitude, old.Longitude, input.Kind);
            if (stop.IsFailure) return null; // let the planner report the problem
            renamed.Add(stop.Value);
        }
        return new RideRoute(renamed, ride.DistanceKm, ride.DurationMinutes, ride.RouteGeometry, ride.RouteSource);
    }

    private static IReadOnlyList<string> Describe(RideChanges changes)
    {
        var names = new List<string>();
        if (changes.HasFlag(RideChanges.Title)) names.Add(RideUpdatedChanges.Title);
        if (changes.HasFlag(RideChanges.Description)) names.Add(RideUpdatedChanges.Description);
        if (changes.HasFlag(RideChanges.StartTime)) names.Add(RideUpdatedChanges.StartTime);
        if (changes.HasFlag(RideChanges.Capacity)) names.Add(RideUpdatedChanges.Capacity);
        if (changes.HasFlag(RideChanges.Difficulty)) names.Add(RideUpdatedChanges.Difficulty);
        if (changes.HasFlag(RideChanges.Route)) names.Add(RideUpdatedChanges.Route);
        if (changes.HasFlag(RideChanges.Category)) names.Add(RideUpdatedChanges.Category);
        return names;
    }
}
