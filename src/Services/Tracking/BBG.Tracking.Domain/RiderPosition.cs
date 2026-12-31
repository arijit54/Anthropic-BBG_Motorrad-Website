namespace BBG.Tracking.Domain;

/// <summary>
/// The latest known position of one rider on one ride. Only the latest fix is kept (no trail):
/// the group needs to know where everyone is now, and less stored location data is less to leak.
/// All positions of a ride are deleted when its session ends.
/// </summary>
public sealed class RiderPosition
{
    private RiderPosition() { } // EF Core

    public Guid RideId { get; private set; }
    public Guid MemberId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public double? SpeedKmh { get; private set; }
    public double? HeadingDegrees { get; private set; }
    public double? AccuracyMetres { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    /// <summary>When the rider's phone was last heard from, whether or not it had moved.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }
    /// <summary>Set while the rider has switched sharing off on purpose.</summary>
    public DateTimeOffset? SharingStoppedAt { get; private set; }
    /// <summary>Set once the leader was told this rider has gone silent, until they are heard from again.</summary>
    public DateTimeOffset? OverdueSince { get; private set; }

    public static RiderPosition First(Guid rideId, Guid memberId, string displayName, PositionFix fix, DateTimeOffset now)
    {
        var position = new RiderPosition { RideId = rideId, MemberId = memberId, DisplayName = displayName, RecordedAt = DateTimeOffset.MinValue };
        position.Apply(fix, displayName, now);
        return position;
    }

    /// <summary>
    /// Applies a fix if it is newer than the one held. Offline phones upload buffered fixes late
    /// and out of order; an older fix must never move a rider backwards.
    /// </summary>
    /// <returns><c>true</c> when the position changed.</returns>
    public bool Apply(PositionFix fix, string displayName, DateTimeOffset now)
    {
        if (fix.RecordedAt <= RecordedAt) return false;

        DisplayName = displayName;
        Latitude = fix.Point.Latitude;
        Longitude = fix.Point.Longitude;
        SpeedKmh = fix.SpeedKmh;
        HeadingDegrees = fix.HeadingDegrees;
        AccuracyMetres = fix.AccuracyMetres;
        RecordedAt = fix.RecordedAt;
        ReceivedAt = now;
        return true;
    }

    /// <summary>The phone reported in.</summary>
    /// <returns><c>true</c> when the leader had been told this rider was silent, and should now hear they are back.</returns>
    public bool HeardFrom(DateTimeOffset now)
    {
        var wasOverdue = OverdueSince is not null;
        (ReceivedAt, SharingStoppedAt, OverdueSince) = (now, null, null);
        return wasOverdue;
    }

    /// <returns><c>false</c> when sharing was already off.</returns>
    public bool StopSharing(DateTimeOffset now)
    {
        if (SharingStoppedAt is not null) return false;
        (SharingStoppedAt, OverdueSince) = (now, null);
        return true;
    }

    public void MarkOverdue(DateTimeOffset now) => OverdueSince ??= now;
}
