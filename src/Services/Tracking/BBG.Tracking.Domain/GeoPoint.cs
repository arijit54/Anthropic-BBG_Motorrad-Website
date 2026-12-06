using BBG.BuildingBlocks.Common.Results;

namespace BBG.Tracking.Domain;

/// <summary>A WGS-84 coordinate.</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    public static Result<GeoPoint> Create(double latitude, double longitude) =>
        double.IsFinite(latitude) && double.IsFinite(longitude) && latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180
            ? new GeoPoint(latitude, longitude)
            : TrackingErrors.InvalidPosition;
}

/// <summary>One GPS fix as the rider's phone recorded it (possibly minutes ago, while offline).</summary>
public sealed record PositionFix(GeoPoint Point, double? SpeedKmh, double? HeadingDegrees, double? AccuracyMetres, DateTimeOffset RecordedAt)
{
    /// <summary>Fixes older than this are dropped: they no longer say where the rider is.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);
    /// <summary>Phones with a slightly fast clock are tolerated; anything further ahead is a bad clock.</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(2);

    public static Result<PositionFix> Create(double latitude, double longitude, double? speedKmh, double? headingDegrees, double? accuracyMetres, DateTimeOffset recordedAt)
    {
        var point = GeoPoint.Create(latitude, longitude);
        if (point.IsFailure) return point.Error;
        if (speedKmh is < 0 or > 400 || headingDegrees is < 0 or > 360 || accuracyMetres is < 0) return TrackingErrors.InvalidPosition;
        // The phone may report its local offset; PostgreSQL timestamptz takes UTC only.
        return new PositionFix(point.Value, speedKmh, headingDegrees, accuracyMetres, recordedAt.ToUniversalTime());
    }

    public bool IsUsableAt(DateTimeOffset now) => RecordedAt <= now + MaxClockSkew && RecordedAt >= now - MaxAge;
}
