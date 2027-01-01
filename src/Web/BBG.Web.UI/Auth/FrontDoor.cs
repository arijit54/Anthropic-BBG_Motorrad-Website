using System.Net;
using BBG.Web.UI.Api;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Auth;

/// <summary>
/// Signing in and joining while the club's servers sleep. Opening the page knocks: a harmless read that wakes the
/// identity service while the rider is still typing, and is repeated until it answers (WakeUpRetryHandler). The form is
/// then sent once, to a service known to be awake, because a write is never repeated.
/// </summary>
public sealed class FrontDoor(Func<Task<HttpStatusCode>> knock, Func<Task<bool>> online, TimeProvider clock)
{
    /// <summary>Services may sleep again five minutes after their last call (platform.bicep).</summary>
    private static readonly TimeSpan StaysAwake = TimeSpan.FromMinutes(4);

    public const string NoInternet = "You're not connected to the internet. Check your connection and try again.";
    public const string NoAnswer = "We couldn't reach the club's servers. Check your connection and try again.";

    private Task<bool>? _knock;
    private DateTimeOffset _answered;

    public FrontDoor(IIdentityApi identity, IJSRuntime js)
        : this(async () => (await identity.GetMyAccountAsync()).Status, async () => await js.InvokeAsync<bool>("bbgOnline"), TimeProvider.System) { }

    /// <summary>Wakes the service, or joins the knock already under way. True once it answered; never throws.</summary>
    public Task<bool> KnockAsync()
    {
        if (_knock is { IsCompleted: false }) return _knock;
        if (_knock is { Result: true } && clock.GetUtcNow() - _answered < StaysAwake) return _knock;
        return _knock = AskAsync();
    }

    /// <summary>Sends the form once the service is awake. Any trouble comes back as an error the page can show.</summary>
    public async Task<ApiResult<T>> SendAsync<T>(Func<Task<ApiResult<T>>> send)
    {
        try
        {
            if (!await online()) return new(default, NoInternet, 0);
            await KnockAsync();
            var result = await send();
            _answered = clock.GetUtcNow();
            return result;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            _knock = null;
            return new(default, NoAnswer, 0);
        }
    }

    private async Task<bool> AskAsync()
    {
        try
        {
            // Signed out, the answer is 401: any answer from the service itself will do.
            if (WakeUpRetryHandler.IsWakingUp(await knock())) return false;
            _answered = clock.GetUtcNow();
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return false; }
    }
}
