using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application.UseCases;

public sealed record StartLiveSessionCommand(Guid RideId, Caller Caller) : ICommand<RideSessionDto>;

internal sealed class StartLiveSessionHandler(
    IRideRosterProvider rosters, IRideSessionRepository sessions, IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<StartLiveSessionCommand, RideSessionDto>
{
    public async Task<Result<RideSessionDto>> HandleAsync(StartLiveSessionCommand command, CancellationToken cancellationToken)
    {
        var roster = await rosters.RequireLeaderAsync(command.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error;
        if (!roster.Value.IsScheduled) return TrackingErrors.RideNotScheduled;

        var now = clock.GetUtcNow();
        var session = await sessions.GetAsync(command.RideId, cancellationToken);
        if (session is null)
        {
            session = RideSession.Start(command.RideId, command.Caller.Id, now);
            sessions.Add(session);
        }
        else
        {
            session.Restart(command.Caller.Id, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feed.SessionChangedAsync(session.ToDto(), cancellationToken);
        return session.ToDto();
    }
}

public sealed record EndLiveSessionCommand(Guid RideId, Caller Caller) : ICommand<RideSessionDto>;

internal sealed class EndLiveSessionHandler(
    IRideRosterProvider rosters, IRideSessionRepository sessions, IRiderPositionRepository positions,
    IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<EndLiveSessionCommand, RideSessionDto>
{
    public async Task<Result<RideSessionDto>> HandleAsync(EndLiveSessionCommand command, CancellationToken cancellationToken)
    {
        var roster = await rosters.RequireLeaderAsync(command.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error;

        var session = await sessions.GetAsync(command.RideId, cancellationToken);
        if (session is null) return TrackingErrors.SessionNotLive;

        session.End(clock.GetUtcNow());
        // Data minimisation: nobody needs to know where a rider was once the ride has stopped.
        await positions.DeleteForRideAsync(command.RideId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await feed.SessionChangedAsync(session.ToDto(), cancellationToken);
        return session.ToDto();
    }
}
