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
