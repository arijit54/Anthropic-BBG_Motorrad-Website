using BBG.BuildingBlocks.Common.Results;

namespace BBG.Tracking.Domain;

/// <summary>
/// A rider on a ride of their own who chose to let other riders see where they are. As on club rides only the latest
/// position is kept, never a trail, and the row goes when they finish or stop sharing.
/// </summary>
public sealed class RiderOut
{
    /// <summary>A rider not heard from for this long is no longer shown, and is forgotten: their phone may have died on the way home.</summary>
    public static readonly TimeSpan ShownFor = TimeSpan.FromHours(1);
    public const int MaxDestinationLength = 120;

    private RiderOut() { } // EF Core

    public Guid MemberId { get; private set; }
    /// <summary>The phone's own id for the ride.</summary>
    public Guid RideId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public double? HeadingDegrees { get; private set; }
    public double? AccuracyMetres { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public string? DestinationName { get; private set; }
    public double? DestinationLatitude { get; private set; }
    public double? DestinationLongitude { get; private set; }

    public static RiderOut For(Guid memberId) => new() { MemberId = memberId };

    /// <summary>The phone reported in. An older fix than the one held never moves the rider back, unless it belongs to a new ride.</summary>
    public void Report(Guid rideId, string displayName, PositionFix fix, Destination? destination, DateTimeOffset now)
    {
        (ReceivedAt, DisplayName) = (now, displayName);
        (DestinationName, DestinationLatitude, DestinationLongitude) = (destination?.Name, destination?.Point.Latitude, destination?.Point.Longitude);
        if (rideId == RideId && fix.RecordedAt <= RecordedAt) return;

        (RideId, Latitude, Longitude, RecordedAt) = (rideId, fix.Point.Latitude, fix.Point.Longitude, fix.RecordedAt);
        (HeadingDegrees, AccuracyMetres) = (fix.HeadingDegrees, fix.AccuracyMetres);
    }
}

/// <summary>Where a rider said they are heading.</summary>
public sealed record Destination(string Name, GeoPoint Point)
{
    public static Result<Destination> Create(string? name, double latitude, double longitude)
    {
        var point = GeoPoint.Create(latitude, longitude);
        if (point.IsFailure) return point.Error;
        var text = name?.Trim() ?? string.Empty;
        if (text.Length == 0) text = "Pinned place";
        return new Destination(text.Length <= RiderOut.MaxDestinationLength ? text : text[..RiderOut.MaxDestinationLength], point.Value);
    }
}
