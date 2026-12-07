using System.Reflection;
using BBG.Mobile.Services;
using BBG.Web.UI;
using Microsoft.Extensions.Logging;

namespace BBG.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddBbgUi<SecureStorageTokenStore, MauiLocationSource, MauiPushRegistrar>(GatewayAddress());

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
            .FirstOrDefault(a => a.Key == name)?.Value is { Length: > 0 } value ? value : null;
}
