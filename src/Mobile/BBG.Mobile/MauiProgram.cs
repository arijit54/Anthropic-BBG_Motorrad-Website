using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BBG.Mobile.Services;
using BBG.Web.UI;
using Microsoft.Extensions.Logging;

namespace BBG.Mobile;

public static class MauiProgram
{
    // MainPage.xaml names the root components only as types, which the trimmer does not follow: keep all of their
    // members (constructor, injected properties). The csproj also keeps the Blazor libraries whole (TrimmerRootAssembly).
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Microsoft.AspNetCore.Components.Web.HeadOutlet))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Routes))]
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddSingleton<BBG.Web.UI.Apps.IAppUpdates, GitHubAppUpdates>(); // before AddBbgUi, which only adds the website's
        builder.Services.AddSingleton<BBG.Web.UI.Riding.IPictureShare, PhonePictureShare>();
#if ANDROID
        builder.Services.AddSingleton<BBG.Web.UI.Apps.IPhoneBars, Platforms.Android.AndroidPhoneBars>();
        builder.Services.AddSingleton<BBG.Web.UI.Riding.IRideTape, Platforms.Android.Riding.AndroidRideTape>();
#endif
        builder.Services.AddBbgUi<SecureStorageTokenStore, MauiLocationSource, MauiPushRegistrar>(GatewayAddress());
        builder.Services.Configure<AccountEmailsOption>(o => o.Enabled = BuildSetting("AccountEmails") == "true");

        builder.Services.Configure<ClubInfo>(club =>
        {
            club.Email = BuildSetting("ClubEmail");
            club.Phone = BuildSetting("ClubPhone");
            club.WhatsApp = BuildSetting("ClubWhatsApp");
            club.Instagram = BuildSetting("ClubInstagram");
            club.Facebook = BuildSetting("ClubFacebook");
            club.YouTube = BuildSetting("ClubYouTube");
        });

        if (ErrorReport.Enabled)
        {
            ErrorReport.Hook();
            builder.Logging.AddProvider(new ErrorReport.Provider());
        }

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    /// <summary>Gateway URL baked in at build time (see GatewayUrl in the project file).</summary>
    private static Uri GatewayAddress() =>
        new(BuildSetting("GatewayUrl") ?? throw new InvalidOperationException("GatewayUrl was not set at build time."));

    /// <summary>A value set at build time with -p:Name=value (see the AssemblyMetadata items in the project file); null when empty.</summary>
    internal static string? BuildSetting(string name) =>
        typeof(MauiProgram).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == name)?.Value?.Trim() is { Length: > 0 } value ? value : null;
}
