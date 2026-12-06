using BBG.Web.UI.Auth;

namespace BBG.Mobile.Services;

/// <summary>
/// Keeps the access token in the platform keystore (Android Keystore / iOS Keychain) instead of
/// browser localStorage. Swapping this in is the only auth change the app needs (Liskov substitution).
/// </summary>
internal sealed class SecureStorageTokenStore : ITokenStore
{
    private const string Key = "bbg.access_token";

    public async ValueTask<string?> GetAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(Key);
        }
        catch (Exception)
        {
            // The keystore can be reset (e.g. after an OS restore). Treat it as signed out.
            SecureStorage.Default.Remove(Key);
            return null;
        }
    }

    public async ValueTask SetAsync(string token) => await SecureStorage.Default.SetAsync(Key, token);

    public ValueTask ClearAsync()
    {
        SecureStorage.Default.Remove(Key);
        return ValueTask.CompletedTask;
    }
}
