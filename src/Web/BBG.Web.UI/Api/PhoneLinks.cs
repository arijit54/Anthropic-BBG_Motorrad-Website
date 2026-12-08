namespace BBG.Web.UI.Api;

/// <summary>Call and WhatsApp links for a rider's phone number.</summary>
public static class PhoneLinks
{
    /// <summary>The number for a tel: link: digits and a leading +.</summary>
    public static string Tel(string phone) => new(phone.Where((c, i) => char.IsAsciiDigit(c) || (c == '+' && i == phone.IndexOf('+'))).ToArray());

    /// <summary>
    /// A WhatsApp chat with the rider, opening with <paramref name="text"/>. Ten-digit numbers are taken as Indian
    /// mobiles (91 in front); a number with a country code is used as written.
    /// </summary>
    public static string WhatsApp(string phone, string? text = null)
    {
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith('0')) digits = digits.TrimStart('0');
        if (digits.Length == 10) digits = "91" + digits;
        return string.IsNullOrEmpty(text) ? $"https://wa.me/{digits}" : $"https://wa.me/{digits}?text={Uri.EscapeDataString(text)}";
    }
}
