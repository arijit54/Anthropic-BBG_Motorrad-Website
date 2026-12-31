using System.Text.Json;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Offline;

/// <summary>Small things this device keeps for itself, so they survive no signal and a closed app.</summary>
public interface IDeviceStore
{
    Task<T?> GetAsync<T>(string key) where T : class;
    Task SetAsync<T>(string key, T value) where T : class;
    Task RemoveAsync(string key);
}

/// <summary>localStorage, in the browser and in the app's web view alike. A full or blocked store is not an error: things just aren't kept.</summary>
internal sealed class LocalDeviceStore(IJSRuntime js) : IDeviceStore
{
    public async Task<T?> GetAsync<T>(string key) where T : class
    {
        try
        {
            var json = await js.InvokeAsync<string?>("localStorage.getItem", key);
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);
        }
        catch (Exception ex) when (ex is JSException or JsonException) { return null; }
    }

    public async Task SetAsync<T>(string key, T value) where T : class
    {
        try { await js.InvokeVoidAsync("localStorage.setItem", key, JsonSerializer.Serialize(value, JsonSerializerOptions.Web)); }
        catch (JSException) { }
    }

    public async Task RemoveAsync(string key)
    {
        try { await js.InvokeVoidAsync("localStorage.removeItem", key); }
        catch (JSException) { }
    }
}
