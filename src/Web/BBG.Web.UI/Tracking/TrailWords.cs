namespace BBG.Web.UI.Tracking;

/// <summary>What trail mode says right now, the same on the card and over the map.</summary>
public sealed record TrailWords(string Main, string Detail, bool Warn = false)
{
    public static TrailWords? For(TrailMode trail)
    {
        if (!trail.IsOn) return null;
        if (trail.Problem is { } problem) return new("No position", problem, Warn: true);
        if (trail.LastFix is null) return new("Waiting for GPS…", "Under open sky this can take a few minutes without signal.");
        if (trail.Place is not { } place) return new("Recording your track", trail.HasRoute ? "" : "This ride has no road route to follow.");

        var line = trail.GoingBack ? "your track" : "the route";
        if (trail.OffRoute) return new(trail.GoingBack ? "Off your track" : "Off the route", $"It is {Text(place.Km)} to the {place.Direction}. Follow the dotted line.", Warn: true);
        if (!place.Joined) return new($"{Text(place.Km)} to {line}", $"Head {place.Direction} to join it.");
        if (place.ToNextStop is not { } next) return new(trail.GoingBack ? "You are back" : "Route finished", trail.GoingBack ? "This is where you started." : "You have reached the last stop.");

        var left = place.KmToEnd is { } end && end - next.Km > 0.2 ? $" · {Text(end)} to the end" : "";
        var stop = trail.GoingBack ? "to where you started" : $"to {place.NextStop}";
        return new(next.Text, stop + (next.ByRoad ? "" : ", in a straight line") + left);
    }

    private static string Text(double km) => new RiderDistance(km, ByRoad: true).Text;
}
