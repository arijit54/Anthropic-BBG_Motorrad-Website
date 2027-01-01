using BBG.Web.UI.Api;
using BBG.Web.UI.Apps;
using BBG.Web.UI.Auth;
using BBG.Web.UI.Offline;
using BBG.Web.UI.Push;
using BBG.Web.UI.Riding;
using BBG.Web.UI.Tracking;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.Web.UI;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the UI's services. Hosts (web, mobile) provide the gateway URL, a token store, the device's GPS and its push service.</summary>
    public static IServiceCollection AddBbgUi<TTokenStore, TLocationSource, TPushRegistrar>(this IServiceCollection services, Uri gatewayBaseAddress)
        where TTokenStore : class, ITokenStore
        where TLocationSource : class, ILocationSource
        where TPushRegistrar : class, IPushRegistrar
    {
        services.AddAuthorizationCore();
        services.AddScoped<ITokenStore, TTokenStore>();
        services.AddScoped<JwtAuthenticationStateProvider>();
        services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
        services.AddTransient<BearerTokenHandler>();

        services.AddTransient(_ => new WakeUpRetryHandler());

        // Reads wait for a sleeping service to wake (WakeUpRetryHandler), so a client may take a couple of minutes.
        void Gateway(HttpClient c)
        {
            c.BaseAddress = gatewayBaseAddress;
            c.Timeout = TimeSpan.FromMinutes(3);
        }

        services.AddHttpClient<IIdentityApi, IdentityApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddScoped<AccountStatus>();
        services.AddTransient(sp => new FrontDoor(sp.GetRequiredService<IIdentityApi>(), sp.GetRequiredService<Microsoft.JSInterop.IJSRuntime>()));
        services.AddHttpClient<IRidesApi, RidesApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IRegistrationsApi, RegistrationsApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IMembersApi, MembersApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<INotificationsApi, NotificationsApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<ITrackingApi, TrackingApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<ICommunityApi, CommunityApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IGearApi, GearApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IBikeLogApi, BikeLogApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IRidingApi, RidingApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IRidersOutApi, RidersOutApi>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>().AddHttpMessageHandler<BearerTokenHandler>();
        services.AddSingleton(new GalleryImages(gatewayBaseAddress));

        // Live map: SignalR hub on the gateway, the host's GPS, and map tiles (hosts may Configure<LiveMapOptions>).
        services.AddSingleton(new TrackingHubAddress(new Uri(gatewayBaseAddress, "api/tracking/hub")));
        services.AddScoped<ILocationSource, TLocationSource>();
        services.AddScoped<LiveRideFactory>();
        services.AddOptions<LiveMapOptions>();

        // Riding without signal: an SOS waits on the phone until it can be sent.
        services.AddScoped<IDeviceStore, LocalDeviceStore>();
        services.AddScoped<SessionKeeper>();
        services.AddScoped<SosOutbox>();
        services.AddScoped<SavedRides>();
        services.AddScoped(sp => new LastSeen(sp.GetRequiredService<IDeviceStore>()));
        services.AddHttpClient<OfflineMaps>(Gateway).AddHttpMessageHandler<WakeUpRetryHandler>();
        services.AddScoped<ITrailSignal, BrowserTrailSignal>();
        services.AddScoped<RoadGuides>();
        services.AddTransient<TrackRecorder>();
        services.AddTransient<TrailMode>();

        // Recording rides (hosts may register their own IRideTape first).
        services.TryAddScoped<IRideTape, BrowserRideTape>();
        services.AddScoped<RideBook>();
        services.AddScoped<RidePictures>();
        services.AddScoped(sp => new RideRecorder(sp.GetRequiredService<IRideTape>(), sp.GetRequiredService<RideBook>()));
        services.AddScoped(sp => new RideSharer(sp.GetRequiredService<RideRecorder>(), sp.GetRequiredService<IDeviceStore>(), sp.GetRequiredService<IRidersOutApi>()));
        services.AddTransient<RidersOutWatch>();

        // SOS alerts as push notifications.
        services.AddScoped<IPushRegistrar, TPushRegistrar>();
        services.AddScoped<PushAlerts>();

        // Footer and About page contact details (hosts may Configure<ClubInfo>).
        services.AddOptions<ClubInfo>();
        services.AddOptions<AccountEmailsOption>(); // off unless the host turns it on

        // The Android app's download (website) and update check (app; hosts may register their own IAppUpdates first).
        services.AddOptions<AppDownloadOption>();
        services.TryAddSingleton<IAppUpdates, NoAppUpdates>();
        return services;
    }

    public static IServiceCollection AddBbgUiForBrowser(this IServiceCollection services, Uri gatewayBaseAddress) =>
        services.AddBbgUi<LocalStorageTokenStore, BrowserLocationSource, BrowserPushRegistrar>(gatewayBaseAddress);
}
