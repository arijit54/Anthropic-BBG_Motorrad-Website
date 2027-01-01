using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application.UseCases;

public sealed record RiderOutDto(
    Guid MemberId, string DisplayName, double Latitude, double Longitude, double? HeadingDegrees, double? AccuracyMetres,
    DateTimeOffset RecordedAt, string? DestinationName, double? DestinationLatitude, double? DestinationLongitude);

public sealed record DestinationReport(string? Name, double Latitude, double Longitude);

/// <summary>"I'm here, on my way to there": the whole of it each time, so a report lost on the way is made good by the next.</summary>
public sealed record ShareMyRideCommand(Guid RideId, Caller Caller, PositionReport? Position, DestinationReport? Destination) : ICommand;

internal sealed class ShareMyRideHandler(IRiderOutRepository riders, IUnitOfWork unitOfWork, TimeProvider clock) : ICommandHandler<ShareMyRideCommand>
{
    public async Task<Result> HandleAsync(ShareMyRideCommand command, CancellationToken cancellationToken)
    {
        if (command.Position is not { } p) return Result.Failure(TrackingErrors.InvalidPosition);
        // No speed: a rider on their own shares where they are, not how fast.
        var fix = PositionFix.Create(p.Latitude, p.Longitude, null, p.HeadingDegrees, p.AccuracyMetres, p.RecordedAt);
        if (fix.IsFailure) return Result.Failure(fix.Error);

        Destination? destination = null;
        if (command.Destination is { } d)
        {
            var to = Destination.Create(d.Name, d.Latitude, d.Longitude);
            if (to.IsFailure) return Result.Failure(to.Error);
            destination = to.Value;
        }

        var now = clock.GetUtcNow();
        if (!fix.Value.IsUsableAt(now)) return Result.Failure(TrackingErrors.InvalidPosition);

        var rider = await riders.GetAsync(command.Caller.Id, cancellationToken);
        if (rider is null) riders.Add(rider = RiderOut.For(command.Caller.Id));
        rider.Report(command.RideId, command.Caller.Name, fix.Value, destination, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record StopSharingMyRideCommand(Caller Caller) : ICommand;

internal sealed class StopSharingMyRideHandler(IRiderOutRepository riders) : ICommandHandler<StopSharingMyRideCommand>
{
    public async Task<Result> HandleAsync(StopSharingMyRideCommand command, CancellationToken cancellationToken)
    {
        await riders.DeleteAsync(command.Caller.Id, cancellationToken);
        return Result.Success();
    }
}

public sealed record GetRidersOutQuery : IQuery<IReadOnlyList<RiderOutDto>>;

internal sealed class GetRidersOutHandler(IRiderOutRepository riders, TimeProvider clock) : IQueryHandler<GetRidersOutQuery, IReadOnlyList<RiderOutDto>>
{
    public async Task<Result<IReadOnlyList<RiderOutDto>>> HandleAsync(GetRidersOutQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RiderOutDto>>.Success(
            (await riders.ListHeardSinceAsync(clock.GetUtcNow() - RiderOut.ShownFor, cancellationToken))
            .Select(r => new RiderOutDto(r.MemberId, r.DisplayName, r.Latitude, r.Longitude, r.HeadingDegrees, r.AccuracyMetres,
                r.RecordedAt, r.DestinationName, r.DestinationLatitude, r.DestinationLongitude))
            .ToList());
}
