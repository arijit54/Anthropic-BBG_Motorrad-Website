using BBG.BuildingBlocks.Common.Results;

namespace BBG.Tracking.Domain;

public enum SessionStatus
{
    Live,
    Ended
}

/// <summary>
/// Live tracking for one ride, switched on and off by the ride leader. A multi-day expedition is
/// ended each evening and started again in the morning, so an ended session can go live again.
/// </summary>
public sealed class RideSession
{
    private RideSession() { } // EF Core

    public Guid RideId { get; private set; }
    public SessionStatus Status { get; private set; }
    public Guid StartedBy { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    public bool IsLive => Status == SessionStatus.Live;

    public static RideSession Start(Guid rideId, Guid leaderId, DateTimeOffset now) => new()
    {
        RideId = rideId,
        Status = SessionStatus.Live,
        StartedBy = leaderId,
        StartedAt = now
    };

    /// <summary>Idempotent: starting a live session changes nothing.</summary>
    public void Restart(Guid leaderId, DateTimeOffset now)
    {
        if (IsLive) return;
        Status = SessionStatus.Live;
        StartedBy = leaderId;
        StartedAt = now;
        EndedAt = null;
    }

    /// <summary>Idempotent: ending an ended session changes nothing.</summary>
    public Result End(DateTimeOffset now)
    {
        if (!IsLive) return Result.Success();
        Status = SessionStatus.Ended;
        EndedAt = now;
        return Result.Success();
    }
}
