using System.Globalization;

namespace BBG.Web.UI.Offline;

/// <summary>Who this rider texts in an emergency. Kept on their own phone only.</summary>
public sealed record EmergencyContact(string Name, string Phone)
{
    internal const string Key = "bbg.sos.contact";

    /// <summary>The number as a phone dials it, or null when it isn't one.</summary>
    public static string? Dialable(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var trimmed = phone.Trim();
        if (trimmed.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '+'))) return null;
        var number = (trimmed.StartsWith('+') ? "+" : "") + string.Concat(trimmed.Where(char.IsAsciiDigit));
        return number.TrimStart('+').Length is >= 7 and <= 15 ? number : null;
    }
}

/// <summary>A ready-written SOS as a text message: SMS often gets through where mobile data does not.</summary>
public static class EmergencyText
{
    public static string Write(string? rider, string? ride, string? message, double? latitude, double? longitude, DateTimeOffset at)
    {
        var where = latitude is { } lat && longitude is { } lon
            ? string.Create(CultureInfo.InvariantCulture, $"Location: https://maps.google.com/?q={lat:0.#####},{lon:0.#####}")
            : "My location is not available.";
        return $"SOS! {(string.IsNullOrWhiteSpace(rider) ? "I need" : rider + " needs")} help"
             + (string.IsNullOrWhiteSpace(message) ? "." : $": {message}.")
             + (string.IsNullOrWhiteSpace(ride) ? "" : $" BBG ride: {ride}.")
             + string.Create(CultureInfo.InvariantCulture, $" At {at.ToLocalTime():HH:mm, d MMM}. {where}");
    }

    /// <summary>Opens the phone's messages app. "?&amp;" is read by both iPhones and Android. Without a number the rider picks who.</summary>
    public static string Link(string? phone, string text) => $"sms:{phone}?&body={Uri.EscapeDataString(text)}";
}
