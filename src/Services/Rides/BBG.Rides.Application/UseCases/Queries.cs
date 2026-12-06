using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

public sealed record GetRideQuery(Guid RideId) : IQuery<RideDetailsDto>;

internal sealed class GetRideHandler(IRideReadModel readModel) : IQueryHandler<GetRideQuery, RideDetailsDto>
{
    public async Task<Result<RideDetailsDto>> HandleAsync(GetRideQuery query, CancellationToken cancellationToken) =>
        await readModel.GetAsync(query.RideId, cancellationToken) is { } ride ? ride : RideErrors.NotFound;
}

public sealed record ListUpcomingRidesQuery(int Take = 50) : IQuery<IReadOnlyList<RideSummaryDto>>;

internal sealed class ListUpcomingRidesHandler(IRideReadModel readModel, TimeProvider clock)
    : IQueryHandler<ListUpcomingRidesQuery, IReadOnlyList<RideSummaryDto>>
{
    public async Task<Result<IReadOnlyList<RideSummaryDto>>> HandleAsync(ListUpcomingRidesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RideSummaryDto>>.Success(
            await readModel.ListUpcomingAsync(clock.GetUtcNow(), Math.Clamp(query.Take, 1, 200), cancellationToken));
}
