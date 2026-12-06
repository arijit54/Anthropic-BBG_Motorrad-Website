namespace BBG.Web.UI.Tracking;

/// <summary>
/// The map's background tiles. OpenStreetMap's own tile servers are fine for a small club; for heavier
/// use their policy asks you to switch to a tile provider (or your own server). Hosts can override this.
/// </summary>
public sealed class LiveMapOptions
{
    public string TileUrl { get; set; } = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    public string Attribution { get; set; } = "&copy; <a href=\"https://www.openstreetmap.org/copyright\">OpenStreetMap</a> contributors";
    public int MaxZoom { get; set; } = 19;

    /// <summary>Where the map opens before anyone shares a position (Kolkata).</summary>
    public double HomeLatitude { get; set; } = 22.5726;
    public double HomeLongitude { get; set; } = 88.3639;
}
