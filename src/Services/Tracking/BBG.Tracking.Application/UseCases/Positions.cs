using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Tracking;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application.UseCases;

public sealed record PositionReport(double Latitude, double Longitude, double? SpeedKmh, double? HeadingDegrees, double? AccuracyMetres, DateTimeOffset RecordedAt);

/// <summary>
/// A batch of fixes from one rider. A phone that lost signal sends everything it buffered once
/// it reconnects; only the newest usable fix moves the rider on the map.
/// </summary>
public sealed record ReportPositionsCommand(Guid RideId, Caller Caller, IReadOnlyList<PositionReport> Reports) : ICommand<PositionsAccepted>;

public sealed record PositionsAccepted(int Received, bool Moved);

internal sealed class ReportPositionsHandler(
    IRideRosterProvider rosters, IRideSessionRepository sessions, IRiderPositionRepository positions, IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork, ILiveRideFeed feed, TimeProvider clock)
    : ICommandHandler<ReportPositionsCommand, PositionsAccepted>
{
    public const int MaxBatch = 100;

    public async Task<Result<PositionsAccepted>> HandleAsync(ReportPositionsCommand command, CancellationToken cancellationToken)
    {
        if (command.Reports is not { Count: > 0 and <= MaxBatch }) return TrackingErrors.NoPositions;

        var fixes = new List<PositionFix>(command.Reports.Count);
        foreach (var r in command.Reports)
        {
            var fix = PositionFix.Create(r.Latitude, r.Longitude, r.SpeedKmh, r.HeadingDegrees, r.AccuracyMetres, r.RecordedAt);
            if (fix.IsFailure) return fix.Error;
            fixes.Add(fix.Value);
        }

        var roster = await rosters.RequireParticipantAsync(command.RideId, command.Caller, cancellationToken);
        if (roster.IsFailure) return roster.Error;

        var session = await sessions.GetAsync(command.RideId, cancellationToken);
        if (session is not { IsLive: true }) return TrackingErrors.SessionNotLive;

        var now = clock.GetUtcNow();
        var latest = fixes.Where(f => f.IsUsableAt(now)).MaxBy(f => f.RecordedAt);

        var position = await positions.GetAsync(command.RideId, command.Caller.Id, cancellationToken);
        bool moved, resumed = false;
        if (position is not null)
        {
            // Any report counts, also one without a newer fix (standing still, or no GPS under a roof).
            resumed = position.SharingStoppedAt is not null;
            if (position.HeardFrom(now))
            {
                var r = roster.Value;
                outbox.Enqueue(new RiderBackInContact(r.RideId, r.Title, position.MemberId, command.Caller.Name,
                    position.MemberId == r.LeaderId ? r.EveryoneExcept(r.LeaderId) : [r.LeaderId]));
            }
        }
        if (latest is null)
        {
            if (position is not null) await unitOfWork.SaveChangesAsync(cancellationToken);
            return new PositionsAccepted(fixes.Count, Moved: false);
        }

        if (position is null)
        {
            position = RiderPosition.First(command.RideId, command.Caller.Id, command.Caller.Name, latest, now);
            positions.Add(position);
            moved = true;
        }
        else
        {
            moved = position.Apply(latest, command.Caller.Name, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (moved || resumed)
        {
            await feed.PositionsChangedAsync(command.RideId, [position.ToDto(roster.Value)], cancellationToken);
        }

        return new PositionsAccepted(fixes.Count, moved);
    }
}
