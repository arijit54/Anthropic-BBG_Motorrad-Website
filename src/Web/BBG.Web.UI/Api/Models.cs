namespace BBG.Web.UI.Api;

// Client-side view models. They mirror the gateway's JSON, not the services' internals:
// the UI never references a service assembly.

public sealed record AuthResponse(Guid UserId, string DisplayName, string Role, string AccessToken, DateTimeOffset ExpiresAt);

public sealed record RideSummary(
    Guid Id, string Title, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, int Capacity, int SeatsAvailable);

public sealed record RideDetails(
    Guid Id, string Title, string? Description, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, string? CancellationReason, int Capacity, int SeatsAvailable, Guid CaptainId);

public sealed class ScheduleRideForm
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string MeetingPoint { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public DateTime StartsAtLocal { get; set; } = DateTime.Today.AddDays(7).AddHours(6);
    public int DistanceKm { get; set; } = 150;
    public int Capacity { get; set; } = 20;
    public string Difficulty { get; set; } = "Easy";
}

public sealed record Registration(
    Guid Id, Guid RideId, string RideTitle, DateTimeOffset RideStartsAt, string Status, string? StatusReason, DateTimeOffset SubmittedAt);

public sealed record Motorcycle(Guid Id, string Make, string Model, int Year, string? RegistrationNumber);

public sealed record MemberProfile(
    Guid Id, string Email, string FullName, string PhoneNumber, string? City, DateTimeOffset JoinedAt, IReadOnlyList<Motorcycle> Motorcycles);

public sealed class ProfileForm
{
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? City { get; set; }
}

public sealed class MotorcycleForm
{
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public int Year { get; set; } = DateTime.Today.Year;
    public string? RegistrationNumber { get; set; }
}

public sealed record NotificationItem(Guid Id, string Category, string Title, string Body, DateTimeOffset CreatedAt, bool IsRead);

// Live tracking and SOS (Tracking service).

public sealed record LiveSession(Guid RideId, string Status, Guid StartedBy, DateTimeOffset StartedAt, DateTimeOffset? EndedAt)
{
    public bool IsLive => Status == "Live";
}

public sealed record LiveRider(
    Guid MemberId, string DisplayName, bool IsLeader, double Latitude, double Longitude,
    double? SpeedKmh, double? HeadingDegrees, double? AccuracyMetres, DateTimeOffset RecordedAt);

public sealed record SosAlert(
    Guid Id, Guid RideId, Guid MemberId, string MemberName, double? Latitude, double? Longitude, string? Message,
    string Status, DateTimeOffset RaisedAt, DateTimeOffset UpdatedAt, string? AcknowledgedByName, string? ResolvedByName)
{
    public bool HasLocation => Latitude is not null && Longitude is not null;

    public string? MapUrl => HasLocation
        ? FormattableString.Invariant($"https://www.google.com/maps/search/?api=1&query={Latitude:0.######},{Longitude:0.######}")
        : null;
}

public sealed record LiveRide(
    Guid RideId, string Title, Guid LeaderId, bool IsLeader, LiveSession? Session,
    IReadOnlyList<LiveRider> Riders, IReadOnlyList<SosAlert> OpenAlerts);

/// <summary>One GPS fix from this device, in the shape the Tracking service accepts.</summary>
public sealed record GeoFix(
    double Latitude, double Longitude, double? SpeedKmh, double? HeadingDegrees, double? AccuracyMetres, DateTimeOffset RecordedAt);

public sealed record PositionsAccepted(int Received, bool Moved);

// Push notifications (Notifications service).

public sealed record PushConfig(string? WebPushPublicKey, IReadOnlyList<string> Platforms);

/// <summary>A device's push address: an FCM token ("fcm"), or a Web Push subscription ("webpush").</summary>
public sealed record PushRegistration(string Platform, string Token, string? P256dh, string? Auth);
