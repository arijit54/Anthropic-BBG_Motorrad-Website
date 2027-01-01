namespace BBG.Web.UI.Apps;

/// <summary>
/// The phone's own status and navigation bars, which the installed app draws behind: the status bar goes with the app's
/// top bar, the navigation bar with the page, and their icons must be dark on light and light on dark. On the website the browser does this, so nothing is registered there.
/// </summary>
public interface IPhoneBars
{
    /// <param name="barColour">The top bar's colour, as "#RRGGBB".</param>
    void Show(bool lightTheme, string barColour, bool lightBar);
}
