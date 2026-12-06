namespace BBG.Web.UI;

/// <summary>
/// The club's public contact details and social pages, shown in the footer and on the About page.
/// Each is optional: anything left empty is simply not shown. The website reads them from the "Club" section
/// of its appsettings.json (deploy/render/build-website.sh writes them from CLUB_* variables).
/// </summary>
public sealed class ClubInfo
{
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? WhatsApp { get; set; }
    public string? Instagram { get; set; }
    public string? Facebook { get; set; }
    public string? YouTube { get; set; }
    public string City { get; set; } = "Kolkata, West Bengal, India";

    public bool HasSocials => !string.IsNullOrWhiteSpace(Instagram) || !string.IsNullOrWhiteSpace(Facebook)
                              || !string.IsNullOrWhiteSpace(YouTube) || !string.IsNullOrWhiteSpace(WhatsApp);
}
