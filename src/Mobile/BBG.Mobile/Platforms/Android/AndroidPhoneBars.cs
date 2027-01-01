using BBG.Web.UI.Apps;

namespace BBG.Mobile.Platforms.Android;

/// <summary>Paints the phone's bars for the rider's theme, and remembers it so the next start has it from the first moment.</summary>
public sealed class AndroidPhoneBars : IPhoneBars
{
    private const string Key = "light-theme";

    public static bool Light => Preferences.Default.Get(Key, false);

    public void Show(bool lightTheme)
    {
        if (lightTheme != Light) Preferences.Default.Set(Key, lightTheme);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            (Platform.CurrentActivity as MainActivity)?.PaintSystemBars();
            if (Application.Current?.Windows is [{ Page: MainPage page }, ..]) page.ShowTheme(lightTheme);
        });
    }
}
