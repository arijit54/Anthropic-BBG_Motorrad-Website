using BBG.Web.UI.Api;
using BBG.Web.UI.Auth;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Web.UI;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the UI's services. Hosts (web, mobile) only provide the gateway URL and a token store.</summary>
    public static IServiceCollection AddBbgUi<TTokenStore>(this IServiceCollection services, Uri gatewayBaseAddress)
        where TTokenStore : class, ITokenStore
    {
        services.AddAuthorizationCore();
        services.AddScoped<ITokenStore, TTokenStore>();
        services.AddScoped<JwtAuthenticationStateProvider>();
        services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
        services.AddTransient<BearerTokenHandler>();

        void Gateway(HttpClient c) => c.BaseAddress = gatewayBaseAddress;
        services.AddHttpClient<IIdentityApi, IdentityApi>(Gateway);
        services.AddHttpClient<IRidesApi, RidesApi>(Gateway).AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IRegistrationsApi, RegistrationsApi>(Gateway).AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IMembersApi, MembersApi>(Gateway).AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<INotificationsApi, NotificationsApi>(Gateway).AddHttpMessageHandler<BearerTokenHandler>();
        return services;
    }

    public static IServiceCollection AddBbgUiForBrowser(this IServiceCollection services, Uri gatewayBaseAddress) =>
        services.AddBbgUi<LocalStorageTokenStore>(gatewayBaseAddress);
}
