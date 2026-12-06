using Microsoft.JSInterop;

namespace BBG.Web.UI.Auth;

/// <summary>Where the access token lives. Browser: localStorage. A MAUI app would provide SecureStorage instead.</summary>
public interface ITokenStore
{
    ValueTask<string?> GetAsync();
    ValueTask SetAsync(string token);
    ValueTask ClearAsync();
}

internal sealed class LocalStorageTokenStore(IJSRuntime js) : ITokenStore
{
    private const string Key = "bbg.access_token";

    public ValueTask<string?> GetAsync() => js.InvokeAsync<string?>("localStorage.getItem", Key);
    public ValueTask SetAsync(string token) => js.InvokeVoidAsync("localStorage.setItem", Key, token);
    public ValueTask ClearAsync() => js.InvokeVoidAsync("localStorage.removeItem", Key);
}
