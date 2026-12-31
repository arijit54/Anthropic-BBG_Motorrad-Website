using BBG.Web.UI.Api;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Tracking;

/// <summary><see cref="ILocationSource"/> over the browser's Geolocation API (wwwroot/js/geolocation.js).</summary>
internal sealed class BrowserLocationSource(IJSRuntime js) : ILocationSource, IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task PrepareAsync()
    {
        try { await ModuleAsync(); }
        catch (JSException) { /* no signal already: tried again on use */ }
    }

    public async Task<GeoFix?> GetCurrentAsync(TimeSpan timeout)
    {
        try
        {
            var module = await ModuleAsync();
            return await module.InvokeAsync<GeoFix?>("current", (int)timeout.TotalMilliseconds);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<IAsyncDisposable> WatchAsync(Func<GeoFix, Task> onFix, Func<string, Task> onError)
    {
        var module = await ModuleAsync();
        var callbacks = DotNetObjectReference.Create(new Callbacks(onFix, onError));
        var watchId = await module.InvokeAsync<int>("watch", callbacks);
        return new Watch(module, watchId, callbacks);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try { await _module.DisposeAsync(); } catch (JSDisconnectedException) { }
        }
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/geolocation.js");

    /// <summary>Called from JavaScript.</summary>
    internal sealed class Callbacks(Func<GeoFix, Task> onFix, Func<string, Task> onError)
    {
        [JSInvokable] public Task OnFix(GeoFix fix) => onFix(fix);
        [JSInvokable] public Task OnError(string message) => onError(message);
    }

    private sealed class Watch(IJSObjectReference module, int watchId, DotNetObjectReference<Callbacks> callbacks) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try { await module.InvokeVoidAsync("clear", watchId); }
            catch (JSDisconnectedException) { }
            finally { callbacks.Dispose(); }
        }
    }
}
