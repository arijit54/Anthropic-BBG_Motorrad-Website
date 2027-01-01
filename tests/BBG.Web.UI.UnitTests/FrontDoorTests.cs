using System.Net;
using BBG.Web.UI.Api;
using BBG.Web.UI.Auth;

namespace BBG.Web.UI.UnitTests;

public class FrontDoorTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private int _knocks, _sent;
    private bool _online = true;

    private FrontDoor Door(Func<Task<HttpStatusCode>> knock) =>
        new(() => { _knocks++; return knock(); }, () => Task.FromResult(_online), _clock);

    private Task<ApiResult<string>> Send()
    {
        _sent++;
        return Task.FromResult(new ApiResult<string>("in", null, HttpStatusCode.OK));
    }

    [Fact]
    public async Task The_form_waits_for_the_knock_and_is_sent_once()
    {
        var awake = new TaskCompletionSource<HttpStatusCode>();
        var door = Door(() => awake.Task);

        _ = door.KnockAsync();                 // the page opens
        var signIn = door.SendAsync(Send);     // the rider is quicker than the server
        Assert.False(signIn.IsCompleted);
        Assert.Equal(0, _sent);

        awake.SetResult(HttpStatusCode.Unauthorized);
        Assert.Equal("in", (await signIn).Value);
        Assert.Equal((1, 1), (_knocks, _sent));
    }

    [Fact]
    public async Task A_page_left_open_knocks_again()
    {
        var door = Door(() => Task.FromResult(HttpStatusCode.Unauthorized));
        await door.KnockAsync();
        _clock.Now += TimeSpan.FromMinutes(3);
        await door.KnockAsync();
        Assert.Equal(1, _knocks);

        _clock.Now += TimeSpan.FromMinutes(2);
        await door.SendAsync(Send);
        Assert.Equal((2, 1), (_knocks, _sent));
    }

    [Fact]
    public async Task Without_internet_it_says_so_and_sends_nothing()
    {
        _online = false;
        var result = await Door(() => Task.FromResult(HttpStatusCode.OK)).SendAsync(Send);

        Assert.Equal(FrontDoor.NoInternet, result.Error);
        Assert.Equal((0, 0), (_knocks, _sent));
    }

    [Fact]
    public async Task A_lost_connection_is_an_error_to_show_not_a_crash()
    {
        var result = await Door(() => throw new HttpRequestException("gone"))
            .SendAsync<string>(() => throw new HttpRequestException("gone"));

        Assert.Equal(FrontDoor.NoAnswer, result.Error);
    }

    [Fact]
    public async Task A_service_still_asleep_is_asked_again_next_time()
    {
        var door = Door(() => Task.FromResult(HttpStatusCode.ServiceUnavailable));
        Assert.False(await door.KnockAsync());
        Assert.False(await door.KnockAsync());
        Assert.Equal(2, _knocks);
    }
}
