using BBG.Web.UI.Auth;

namespace BBG.Mobile.Services;

/// <summary>
/// Keeps the access token in the platform keystore (Android Keystore / iOS Keychain) instead of
/// browser localStorage. Swapping this in is the only auth change the app needs (Liskov substitution).
///
/// The Android keystore is not reliable on every phone: some manufacturers' keystores fail outright, and a restored
/// backup can leave encrypted data the phone can no longer read. Then every call throws, the app could never tell
/// whether anyone is signed in, and it stopped at "Authorizing…". So a failing keystore is wiped once, and if it
/// still fails the token is kept in the app's private preferences instead (readable only by this app), with a
/// short lifetime anyway because the token expires.
/// </summary>
internal sealed class SecureStorageTokenStore : ITokenStore
{
    private const string Key = "bbg.access_token";
    private const string FallbackKey = "bbg.access_token.fallback";

    private static bool _keystoreBroken;

    public async ValueTask<string?> GetAsync()
    {
        if (!_keystoreBroken)
        {
            try
            {
                return await SecureStorage.Default.GetAsync(Key);
            }
            catch (Exception)
            {
                // Unreadable data (e.g. after an OS restore): wipe it and try once more before giving up on the keystore.
                try
                {
                    SecureStorage.Default.RemoveAll();
                    return await SecureStorage.Default.GetAsync(Key);
                }
                catch (Exception)
                {
                    _keystoreBroken = true;
                }
            }
        }

        return Preferences.Default.Get<string?>(FallbackKey, null);
    }

    public async ValueTask SetAsync(string token)
    {
        if (!_keystoreBroken)
        {
            try
            {
                await SecureStorage.Default.SetAsync(Key, token);
                Preferences.Default.Remove(FallbackKey);
                return;
            }
            catch (Exception)
            {
                _keystoreBroken = true;
            }
        }

        Preferences.Default.Set(FallbackKey, token);
    }

    public ValueTask ClearAsync()
    {
        try { SecureStorage.Default.Remove(Key); }
        catch (Exception) { _keystoreBroken = true; }
        Preferences.Default.Remove(FallbackKey);
        return ValueTask.CompletedTask;
    }
}
