using BBG.Web.UI.Auth;
using Xunit;

namespace BBG.Web.UI.UnitTests;

public class JwtAuthenticationStateProviderTests
{
    private sealed class BrokenStore : ITokenStore
    {
        public ValueTask<string?> GetAsync() => throw new InvalidOperationException("keystore failure");
        public ValueTask SetAsync(string token) => throw new InvalidOperationException("keystore failure");
        public ValueTask ClearAsync() => throw new InvalidOperationException("keystore failure");
    }

    private sealed class FixedStore(string? token) : ITokenStore
    {
        public string? Token { get; private set; } = token;
        public ValueTask<string?> GetAsync() => ValueTask.FromResult(Token);
        public ValueTask SetAsync(string token) { Token = token; return ValueTask.CompletedTask; }
        public ValueTask ClearAsync() { Token = null; return ValueTask.CompletedTask; }
    }

    [Fact]
    public async Task A_broken_token_store_means_signed_out_not_stuck()
    {
        var state = await new JwtAuthenticationStateProvider(new BrokenStore()).GetAuthenticationStateAsync();
        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task A_mangled_token_is_dropped()
    {
        var store = new FixedStore("not.a-real.token!");
        var state = await new JwtAuthenticationStateProvider(store).GetAuthenticationStateAsync();
        Assert.False(state.User.Identity?.IsAuthenticated);
        Assert.Null(store.Token);
    }
}
