namespace BBG.Web.UI.Apps;

/// <summary>
/// The phone's own status and navigation bars, which the installed app draws behind: their icons must be dark on the
/// light theme and light on the dark one. On the website the browser does this, so nothing is registered there.
/// </summary>
public interface IPhoneBars
{
    void Show(bool lightTheme);
}
