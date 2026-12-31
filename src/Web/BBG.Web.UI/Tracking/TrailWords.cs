namespace BBG.Web.UI.Tracking;

/// <summary>What trail mode says right now, the same on the card and over the map.</summary>
public sealed record TrailWords(string Main, string Detail, bool Warn = false, bool FillUp = false)
{
    public static TrailWords? For(TrailMode trail)
    {
        var words = ForPlace(trail);
        if (words is null or { Warn: true } || trail.LastFix is not { } fix || trail.KmFromStart is not { } km) return words;
        if (trail.Help.FillUpFor(km) is { Station: { } station } gap)
        {
            var away = gap.FromKm - km;
            return words with { Detail = $"{words.Detail}. Fill up{(away < 0.1 ? " here" : $" in {Text(away)}")} ({station.Title}): no other pump on our map for {gap.Km:0} km", FillUp = true };
        }
        return trail.Help.Next("F", fix, km) is { Direction: null, Back: false } fuel ? words with { Detail = $"{words.Detail} · fuel in {fuel.Distance.Text}" } : words;
    }

    private static TrailWords? ForPlace(TrailMode trail)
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
