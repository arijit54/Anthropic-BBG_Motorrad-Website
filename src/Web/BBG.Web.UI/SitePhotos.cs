namespace BBG.Web.UI;

/// <summary>
/// The club's own photographs for the site's photo slots. A slot with no photo shows the designed mountain
/// artwork instead, so the site looks finished before any photo arrives.
///
/// To add one: run <c>tools/photos/prepare.sh original.jpg hero</c>, which writes <c>wwwroot/photos/hero-{640,1280,1920}.{webp,jpg}</c>
/// (resized, compressed, metadata and GPS stripped), then add an entry below with a description for screen readers.
/// </summary>
public static class SitePhotos
{
    public sealed record SitePhoto(string Name, string Alt, int[] Widths, string Focus = "50% 50%");

    /// <summary>The widths prepare.sh writes. Phones get 640, laptops 1280, large screens 1920.</summary>
    public static readonly int[] StandardWidths = [640, 1280, 1920];

    // Slot name → photo. Slots used by the site: hero, expeditions, live, community, membership, about.
    private static readonly Dictionary<string, SitePhoto> Photos = new(StringComparer.OrdinalIgnoreCase)
    {
        // ["hero"] = new("hero", "A BBG rider on a mountain road in Sikkim at dawn", StandardWidths, "60% 50%"),
    };

    public static SitePhoto? For(string slot) => Photos.GetValueOrDefault(slot);
}
