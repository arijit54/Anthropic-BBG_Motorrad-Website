using BBG.Web.UI.Api;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Push;

/// <summary><see cref="IPushRegistrar"/> over Web Push: wwwroot/js/push.js and the push-sw.js service worker.</summary>
internal sealed class BrowserPushRegistrar(IJSRuntime js) : IPushRegistrar, IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<Opener>? _opener;

    public string Platform => "webpush";

    public async Task<PushPermission> GetPermissionAsync() =>
        await (await ModuleAsync()).InvokeAsync<string>("permission") switch
        {
            "granted" => PushPermission.Granted,
            "denied" => PushPermission.Denied,
            "prompt" => PushPermission.Prompt,
            "home-screen" => PushPermission.NeedsHomeScreen,
            _ => PushPermission.Unsupported
        };

    public async Task<PushRegistration?> GetCurrentAsync() => await (await ModuleAsync()).InvokeAsync<PushRegistration?>("current");

    public async Task<PushSubscribeResult> SubscribeAsync(string? webPushPublicKey) =>
        await (await ModuleAsync()).InvokeAsync<PushSubscribeResult>("subscribe", webPushPublicKey);

    public async Task UnsubscribeAsync() => await (await ModuleAsync()).InvokeVoidAsync("unsubscribe");

    public async Task ListenForOpensAsync(Func<string, Task> open)
    {
        if (_opener is not null) return;
        _opener = DotNetObjectReference.Create(new Opener(open));
        await (await ModuleAsync()).InvokeVoidAsync("listen", _opener);
    }

    public async ValueTask DisposeAsync()
    {
        _opener?.Dispose();
        if (_module is not null)
        {
            try { await _module.DisposeAsync(); } catch (JSDisconnectedException) { }
        }
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/push.js");

    internal sealed class Opener(Func<string, Task> open)
    {
        [JSInvokable] public Task Open(string link) => open(link);
    }
}
