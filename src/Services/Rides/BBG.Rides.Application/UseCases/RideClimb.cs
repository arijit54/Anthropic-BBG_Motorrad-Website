using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

/// <summary>The hills on a ride's road: [km from the start, metres above the sea] along it, and how much it climbs and descends in all.</summary>
public sealed record RideClimbDto(IReadOnlyList<double[]> Points, int UpMetres, int DownMetres);

public sealed record GetRideClimbQuery(Guid RideId) : IQuery<RideClimbDto>;

internal sealed class GetRideClimbHandler(IRideReadModel readModel, IRoadHeights heights) : IQueryHandler<GetRideClimbQuery, RideClimbDto>
{
    public async Task<Result<RideClimbDto>> HandleAsync(GetRideClimbQuery query, CancellationToken cancellationToken)
    {
        if (await readModel.GetAsync(query.RideId, cancellationToken) is not { } ride) return RideErrors.NotFound;
        return ride.RouteGeometry is { Length: > 0 } road && await heights.AlongAsync(road, cancellationToken) is { } climb
            ? climb
            : RideErrors.NoClimb;
    }
}
