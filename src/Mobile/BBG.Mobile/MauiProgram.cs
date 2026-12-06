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
        builder.Services.AddBbgUi<SecureStorageTokenStore, MauiLocationSource>(GatewayAddress());

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    /// <summary>Gateway URL baked in at build time (see GatewayUrl in the project file).</summary>
    private static Uri GatewayAddress() =>
        new(typeof(MauiProgram).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "GatewayUrl")?.Value
            ?? throw new InvalidOperationException("GatewayUrl was not set at build time."));
}
