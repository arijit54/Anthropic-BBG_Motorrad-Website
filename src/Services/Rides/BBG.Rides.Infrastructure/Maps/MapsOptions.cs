namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Where road routes and place names come from. The defaults are OpenStreetMap's free public servers (OSRM's demo
/// router and Nominatim), which are fine for a club planning a few rides; both ask heavier users to run their own.
/// </summary>
public sealed class MapsOptions
{
    public const string SectionName = "Maps";

    /// <summary>An OSRM server; <c>route/v1/driving/…</c> is appended. Empty turns road routing off (straight lines).</summary>
    public string OsrmBaseUrl { get; set; } = "https://router.project-osrm.org/";

    /// <summary>More OSRM servers, comma-separated, tried in turn when the first can't answer. Default: FOSSGIS's
    /// free car router (the German OpenStreetMap association), which runs the same software.</summary>
    public string OsrmFallbackBaseUrls { get; set; } = "https://routing.openstreetmap.de/routed-car/";

    /// <summary>A Valhalla server, the last router tried (a different engine on other machines). Empty: not used.</summary>
    public string ValhallaBaseUrl { get; set; } = "https://valhalla1.openstreetmap.de/";

    /// <summary>A router that failed is skipped for this long, so the planner doesn't wait on it for every change.</summary>
    public TimeSpan RouterRestAfterFailure { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>A Nominatim server; <c>search</c> and <c>reverse</c> are appended. Empty turns place search off.</summary>
    public string NominatimBaseUrl { get; set; } = "https://nominatim.openstreetmap.org/";

    /// <summary>A Photon server (komoot's search over OpenStreetMap); <c>api</c> is appended. Searched together with
    /// Nominatim for names typed partly or misspelt. Empty leaves only Nominatim.</summary>
    public string PhotonBaseUrl { get; set; } = "https://photon.komoot.io/";

    /// <summary>Heights as "terrarium" tiles, for the climb on a ride's page. Default: the Terrain Tiles open data set on
    /// AWS, free to use. Empty turns it off.</summary>
    public string TerrainTileUrl { get; set; } = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png";

    /// <summary>Nominatim's usage policy asks every application to identify itself.</summary>
    public string UserAgent { get; set; } = "BBG-Motorrad-Rides/1.0 (+https://bbgmotorrad.com)";

    /// <summary>Optional two-letter country codes (comma-separated) that place search keeps to, e.g. "in".</summary>
    public string? CountryCodes { get; set; }

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
