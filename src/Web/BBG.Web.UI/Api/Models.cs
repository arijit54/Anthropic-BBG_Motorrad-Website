namespace BBG.Web.UI.Api;

// Client-side view models. They mirror the gateway's JSON, not the services' internals:
// the UI never references a service assembly.

public sealed record AuthResponse(Guid UserId, string DisplayName, string Role, string AccessToken, DateTimeOffset ExpiresAt);

public sealed record AccountInfo(Guid Id, string Email, string DisplayName, string Role, bool EmailVerified, DateTimeOffset? PasswordChangedAt);

/// <summary>An account as captains see it on the "Manage riders" page.</summary>
public sealed record ClubAccount(Guid Id, string DisplayName, string Email, string Role, DateTimeOffset CreatedAt)
{
    public bool IsCaptain => Role == "admin";
}

public sealed record ClubAccountPage(List<ClubAccount> Items, int PageNumber, int PageSize, bool HasMore);

public sealed record RideSummary(
    Guid Id, string Title, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, int Capacity, int SeatsAvailable,
    string Category = "DayRide", DateTimeOffset? EndsAt = null, bool Featured = false, IReadOnlyList<string>? Via = null,
    int WaitlistCount = 0, RidePosterImage? Poster = null)
{
    /// <summary>"KOLKATA → NAMCHI → PELLING → GANGTOK": start, the places in between, finish.</summary>
    public IReadOnlyList<string> Route => [MeetingPoint, .. Via ?? [], Destination];
}

public sealed record RideDetails(
    Guid Id, string Title, string? Description, string MeetingPoint, string Destination, DateTimeOffset StartsAt,
    int DistanceKm, string Difficulty, string Status, string? CancellationReason, int Capacity, int SeatsAvailable, Guid CaptainId,
    IReadOnlyList<RouteStop>? Stops = null, int? DurationMinutes = null, string? RouteGeometry = null, string? RouteSource = null,
    string Category = "DayRide", DateTimeOffset? EndsAt = null, bool Featured = false, int WaitlistCount = 0,
    RidePosterImage? Poster = null)
{
    public RideSummary ToSummary() => new(Id, Title, MeetingPoint, Destination, StartsAt, DistanceKm, Difficulty, Status, Capacity, SeatsAvailable,
        Category, EndsAt, Featured, Stops is { Count: > 2 } ? Stops.Skip(1).SkipLast(1).Select(s => s.Name).ToList() : [], WaitlistCount, Poster);

    public bool HasRoute => Stops is { Count: >= 2 };
}

/// <summary>A point on a ride's route, as the gateway sends and accepts it.</summary>
public sealed record RouteStop(string Name, double Latitude, double Longitude, string Kind = "Waypoint");

/// <summary>The hills along a ride's road: [km from the start, metres above the sea], and the climb and descent in all.</summary>
public sealed record RideClimb(IReadOnlyList<double[]> Points, int UpMetres, int DownMetres);

/// <summary>What riders do at a stop: its label and its icon on the map and in the stop list.</summary>
public static class StopKinds
{
    public const string Waypoint = "Waypoint";

    public static readonly (string Key, string Label, string Icon)[] All =
    [
        ("Waypoint", "Waypoint", "waypoint"),
        ("Fuel", "Fuel", "fuel"),
        ("Food", "Food", "food"),
        ("Break", "Chai break", "cup"),
        ("Viewpoint", "Viewpoint", "mountain"),
        ("Regroup", "Regroup", "users"),
        ("Overnight", "Overnight", "bed"),
    ];

    public static string Label(string? kind) => All.FirstOrDefault(k => k.Key == kind).Label ?? "Waypoint";
    public static string Icon(string? kind) => All.FirstOrDefault(k => k.Key == kind).Icon ?? "waypoint";
    public static bool IsTyped(string? kind) => kind is not null && kind != Waypoint && All.Any(k => k.Key == kind);

    /// <summary>"2 fuel stops · 1 overnight" for a ride's route.</summary>
    public static string Summary(IEnumerable<RouteStop> stops) => string.Join(" · ", stops
        .Where(s => IsTyped(s.Kind)).GroupBy(s => s.Kind).OrderBy(g => Array.FindIndex(All, k => k.Key == g.Key))
        .Select(g => g.Key switch
        {
            "Fuel" => g.Count() == 1 ? "1 fuel stop" : $"{g.Count()} fuel stops",
            "Food" => g.Count() == 1 ? "1 meal" : $"{g.Count()} meals",
            "Break" => g.Count() == 1 ? "1 chai break" : $"{g.Count()} chai breaks",
            "Viewpoint" => g.Count() == 1 ? "1 viewpoint" : $"{g.Count()} viewpoints",
            "Regroup" => g.Count() == 1 ? "1 regroup" : $"{g.Count()} regroups",
            _ => g.Count() == 1 ? "1 night" : $"{g.Count()} nights",
        }));
}

/// <summary>A measured route while the captain plans it. Source is "Road" or "StraightLine".</summary>
public sealed record RoutePlan(
    IReadOnlyList<RouteStop> Stops, double DistanceKm, int? DurationMinutes, string? Geometry, IReadOnlyList<double> LegsKm, string Source)
{
    public bool IsRoad => Source == "Road";
}

public sealed record Place(string Name, string Address, double Latitude, double Longitude);

/// <summary>A stop being edited. The key keeps each row's identity while stops are moved around.</summary>
public sealed class PlannedStop
{
    public Guid Key { get; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Kind { get; set; } = StopKinds.Waypoint;

    /// <summary>True until the captain types a name of their own; until then a looked-up name may replace it.</summary>
    public bool NameIsSuggested { get; set; }

    public RouteStop ToStop() => new(Name.Trim(), Latitude, Longitude, Kind);
}

/// <summary>Everything a captain fills in to plan or change a ride. The distance comes from the route.</summary>
/// <summary>A ride's poster: fetch it with <see cref="GalleryImages.PosterThumb"/> or <see cref="GalleryImages.PosterLarge"/>.</summary>
public sealed record RidePosterImage(Guid Id, int Width, int Height);

public sealed class RideForm
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartsAtLocal { get; set; } = DateTime.Today.AddDays(7).AddHours(6);
    public int Capacity { get; set; } = 20;
    public string Difficulty { get; set; } = "Easy";
    public string Category { get; set; } = "DayRide";
    public DateTime? EndsAtLocal { get; set; }
    public bool Featured { get; set; }
    public List<PlannedStop> Stops { get; set; } = [];

    /// <summary>The poster the ride has now; null for a new ride or one without.</summary>
    public RidePosterImage? CurrentPoster { get; set; }

    /// <summary>A poster chosen in this form, prepared in the browser and uploaded once the ride is saved.</summary>
    public PreparedPhoto? NewPoster { get; set; }

    /// <summary>The captain took the current poster away.</summary>
    public bool RemovePoster { get; set; }

    /// <summary>Whether saving the ride should also upload or remove its poster.</summary>
    public bool PosterChanged => NewPoster is not null || (RemovePoster && CurrentPoster is not null);

    public static RideForm From(RideDetails ride) => new()
    {
        CurrentPoster = ride.Poster,
        Title = ride.Title,
        Description = ride.Description,
        StartsAtLocal = ride.StartsAt.LocalDateTime,
        Capacity = ride.Capacity,
        Difficulty = ride.Difficulty,
        Category = ride.Category,
        EndsAtLocal = ride.EndsAt?.LocalDateTime,
        Featured = ride.Featured,
        Stops = (ride.Stops ?? []).Select(s => new PlannedStop { Name = s.Name, Latitude = s.Latitude, Longitude = s.Longitude, Kind = s.Kind ?? StopKinds.Waypoint }).ToList()
    };
}

public sealed record Registration(
    Guid Id, Guid RideId, string RideTitle, DateTimeOffset RideStartsAt, string Status, string? StatusReason, DateTimeOffset SubmittedAt,
    int WaitlistPosition = 0)
{
    /// <summary>Pending, waitlisted or confirmed: the rider still has a claim on the ride.</summary>
    public bool IsActive => Status is "Pending" or "Waitlisted" or "Confirmed";
}

public sealed record Motorcycle(
    Guid Id, string Make, string Model, int Year, string? RegistrationNumber,
    string? Nickname = null, string? Story = null, Guid? PhotoId = null, int PhotoWidth = 0, int PhotoHeight = 0)
{
    public string Name => $"{Make} {Model}";
}

public sealed record MemberProfile(
    Guid Id, string Email, string FullName, string PhoneNumber, string? City, DateTimeOffset JoinedAt, IReadOnlyList<Motorcycle> Motorcycles,
    string? Handle = null, string? Bio = null, int? RidingSince = null);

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
    public string? Nickname { get; set; }
    public string? Story { get; set; }

    public static MotorcycleForm From(Motorcycle bike) => new()
    {
        Make = bike.Make, Model = bike.Model, Year = bike.Year, RegistrationNumber = bike.RegistrationNumber,
        Nickname = bike.Nickname, Story = bike.Story
    };
}

/// <summary>The rider page every rider has. The handle is its address: bbgmotorrad.com/riders/handle.</summary>
public sealed class ShowcaseForm
{
    public const int MaxBio = 600;

    public string? Handle { get; set; }
    public string? Bio { get; set; }
    public int? RidingSince { get; set; }

    public static ShowcaseForm From(MemberProfile p) => new()
    {
        Handle = p.Handle ?? RiderHandles.Suggest(p.FullName), Bio = p.Bio, RidingSince = p.RidingSince
    };
}

public static class RiderHandles
{
    /// <summary>A first suggestion from the rider's name: "Asha Rao" becomes "asha-rao".</summary>
    public static string Suggest(string fullName)
    {
        var parts = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var c in fullName.Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') current.Append(c);
            else if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            else if (current.Length > 0) { parts.Add(current.ToString()); current.Clear(); }
        }
        if (current.Length > 0) parts.Add(current.ToString());

        var handle = string.Join('-', parts);
        if (handle.Length > 30) handle = handle[..30].TrimEnd('-');
        return handle.Length >= 3 ? handle : "rider";
    }

    /// <summary>"Riding since 2009 · 17 years".</summary>
    public static string? Years(int? since)
    {
        if (since is not { } year) return null;
        var years = DateTime.Today.Year - year;
        return years switch { <= 0 => $"Riding since {year}", 1 => $"Riding since {year} · 1 year", _ => $"Riding since {year} · {years} years" };
    }
}

/// <summary>A bike as the public sees it.</summary>
public sealed record ShowcaseBike(
    Guid Id, string Make, string Model, int Year, string? Nickname, string? Story, Guid? PhotoId, int PhotoWidth, int PhotoHeight)
{
    public string Name => $"{Make} {Model}";
}

public sealed record RiderCard(
    string Handle, string FullName, string? City, int? RidingSince, string? Bio, int BikeCount, string? LeadBike, Guid? CoverPhotoId,
    DateTimeOffset JoinedAt);

public sealed record RiderProfile(
    string Handle, string FullName, string? City, string? Bio, int? RidingSince, DateTimeOffset JoinedAt, IReadOnlyList<ShowcaseBike> Bikes);

public sealed record RiderPage(List<RiderCard> Items, int PageNumber, int PageSize, bool HasMore);

public static class Initials
{
    public static string Of(string? name) => string.Concat((name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Take(2).Select(part => char.ToUpperInvariant(part[0])));
}

public sealed record NotificationItem(Guid Id, string Category, string Title, string Body, DateTimeOffset CreatedAt, bool IsRead);

// Live tracking and SOS (Tracking service).

public sealed record LiveSession(Guid RideId, string Status, Guid StartedBy, DateTimeOffset StartedAt, DateTimeOffset? EndedAt)
{
    public bool IsLive => Status == "Live";
}

public sealed record LiveRider(
    Guid MemberId, string DisplayName, bool IsLeader, double Latitude, double Longitude,
    double? SpeedKmh, double? HeadingDegrees, double? AccuracyMetres, DateTimeOffset RecordedAt, bool SharingStopped = false);

public sealed record SosAlert(
    Guid Id, Guid RideId, Guid MemberId, string MemberName, double? Latitude, double? Longitude, string? Message,
    string Status, DateTimeOffset RaisedAt, DateTimeOffset UpdatedAt, string? AcknowledgedByName, string? ResolvedByName,
    DateTimeOffset? PressedAt = null)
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

public sealed record RosterRider(
    Guid MemberId, string FullName, string? City, string? Handle, string Status, int WaitlistPosition, DateTimeOffset RegisteredAt,
    string? PhoneNumber, bool IsYou);

/// <summary>Who's riding. <see cref="AsCaptain"/>: every registration with phone numbers; otherwise the confirmed riders.</summary>
public sealed record RideRosterInfo(bool AsCaptain, List<RosterRider> Riders, int WaitlistCount, int PendingCount);
