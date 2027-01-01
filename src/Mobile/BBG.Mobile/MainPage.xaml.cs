namespace BBG.Mobile;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
#if ANDROID
        ShowTheme(Platforms.Android.AndroidPhoneBars.Light);
#endif
    }

    /// <summary>The colour behind the web page: seen for a moment at the start, and behind the phone's own bars.</summary>
    public void ShowTheme(bool light) => BackgroundColor = Color.FromArgb(light ? "#F6F5F1" : "#0A0A0A");
}
