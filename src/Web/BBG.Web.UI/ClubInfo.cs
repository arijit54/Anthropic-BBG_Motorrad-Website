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

    /// <summary>
    /// The address that opens a WhatsApp chat with the club. WhatsApp may be a phone number in international form
    /// ("+91 98300 12345"), which opens a chat with that number and, when given, a message already typed; or a full
    /// link such as a group invite (https://chat.whatsapp.com/...), used as it is. Null when none is set.
    /// </summary>
    public string? WhatsAppLink(string? message = null)
    {
        var value = WhatsApp?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return value;

        var digits = new string(value.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length < 8) return null;
        return string.IsNullOrWhiteSpace(message) ? $"https://wa.me/{digits}" : $"https://wa.me/{digits}?text={Uri.EscapeDataString(message)}";
    }

    public bool HasSocials => !string.IsNullOrWhiteSpace(Instagram) || !string.IsNullOrWhiteSpace(Facebook)
                              || !string.IsNullOrWhiteSpace(YouTube) || WhatsAppLink() is not null;
}
