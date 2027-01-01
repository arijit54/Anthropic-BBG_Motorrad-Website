using BBG.Web.UI.Apps;

namespace BBG.Mobile.Platforms.Android;

/// <summary>Paints the phone's bars for the rider's theme, and remembers it so the next start has it from the first moment.</summary>
public sealed class AndroidPhoneBars : IPhoneBars
{
    private const string Key = "light-theme", ColourKey = "bar-colour", LightBarKey = "light-bar";

    public static bool Light => Preferences.Default.Get(Key, false);
    public static string BarColour => Preferences.Default.Get(ColourKey, "#0A0A0A");
    public static bool LightBar => Preferences.Default.Get(LightBarKey, false);

    public void Show(bool lightTheme, string barColour, bool lightBar)
    {
        if (lightTheme != Light) Preferences.Default.Set(Key, lightTheme);
        if (barColour != BarColour) Preferences.Default.Set(ColourKey, barColour);
        if (lightBar != LightBar) Preferences.Default.Set(LightBarKey, lightBar);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            (Platform.CurrentActivity as MainActivity)?.PaintSystemBars();
            if (Application.Current?.Windows is [{ Page: MainPage page }, ..]) page.ShowTheme(lightTheme);
        });
    }
}
