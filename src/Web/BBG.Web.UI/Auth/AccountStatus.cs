using BBG.Web.UI.Api;
using Microsoft.AspNetCore.Components.Authorization;

namespace BBG.Web.UI.Auth;

/// <summary>
/// The signed-in member's own account (e-mail, whether it is verified), read once and shared by the verify banner,
/// the profile and the verify page. Forgotten when the member signs in or out.
/// </summary>
public sealed class AccountStatus : IDisposable
{
    private readonly IIdentityApi _identity;
    private readonly AuthenticationStateProvider _auth;
    private Task<AccountInfo?>? _loading;

    public AccountStatus(IIdentityApi identity, AuthenticationStateProvider auth)
    {
        _identity = identity;
        _auth = auth;
        _auth.AuthenticationStateChanged += OnAuthChanged;
    }

    /// <summary>
    /// Raised when the account changes (read, verified, signed in or out), so views can redraw from <see cref="Current"/>.
    /// Handlers only redraw: calling <see cref="GetAsync"/> from one could loop while Identity is unreachable.
    /// </summary>
    public event Action? Changed;

    public AccountInfo? Current { get; private set; }

    /// <summary>The account, read from Identity the first time (null when signed out or unreachable).</summary>
    public Task<AccountInfo?> GetAsync() => _loading ??= LoadAsync();

    public async Task<AccountInfo?> RefreshAsync()
    {
        _loading = null;
        return await GetAsync();
    }

    /// <summary>The verify page confirmed the address: show it straight away, without asking again.</summary>
    public void MarkVerified()
    {
        if (Current is not null) Current = Current with { EmailVerified = true };
        Changed?.Invoke();
    }

    private async Task<AccountInfo?> LoadAsync()
    {
        try
        {
            var state = await _auth.GetAuthenticationStateAsync();
            if (state.User.Identity?.IsAuthenticated != true) { Current = null; return null; }

            var result = await _identity.GetMyAccountAsync();
            Current = result.IsSuccess ? result.Value : null;
            if (!result.IsSuccess) _loading = null; // try again next time
        }
        catch (Exception)
        {
            Current = null;
            _loading = null;
        }

        Changed?.Invoke();
        return Current;
    }

    private void OnAuthChanged(Task<AuthenticationState> state)
    {
        Current = null;
        _loading = null;
        Changed?.Invoke();
        _ = GetAsync(); // read the new member's account (raises Changed when done)
    }

    public void Dispose() => _auth.AuthenticationStateChanged -= OnAuthChanged;
}
