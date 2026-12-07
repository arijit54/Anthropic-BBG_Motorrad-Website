using System.Net;
using BBG.Web.UI.Api;
using Xunit;

namespace BBG.Web.UI.UnitTests;

public class WakeUpRetryHandlerTests
{
    private sealed class Scripted(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answers[Math.Min(Calls++, answers.Length - 1)]());
    }

    private static HttpResponseMessage Status(HttpStatusCode code) => new(code);
    private static HttpResponseMessage NoAnswer() => throw new HttpRequestException("connection reset");

    private static (HttpClient Client, Scripted Inner) Client(TimeSpan budget, params Func<HttpResponseMessage>[] answers)
    {
        var inner = new Scripted(answers);
        var handler = new WakeUpRetryHandler(budget, _ => TimeSpan.FromMilliseconds(1)) { InnerHandler = inner };
        return (new HttpClient(handler) { BaseAddress = new Uri("http://gateway/") }, inner);
    }

    [Fact]
    public async Task A_read_waits_for_a_sleeping_service_to_answer()
    {
        var (http, inner) = Client(TimeSpan.FromSeconds(5),
            () => Status(HttpStatusCode.BadGateway), NoAnswer, () => Status(HttpStatusCode.ServiceUnavailable), () => Status(HttpStatusCode.OK));

        var response = await http.GetAsync("api/rides");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(4, inner.Calls);
    }

    [Fact]
    public async Task A_write_is_never_repeated()
    {
        var (http, inner) = Client(TimeSpan.FromSeconds(5), () => Status(HttpStatusCode.BadGateway), () => Status(HttpStatusCode.OK));

        var response = await http.PostAsync("api/registrations", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Real_errors_are_returned_at_once()
    {
        var (http, inner) = Client(TimeSpan.FromSeconds(5), () => Status(HttpStatusCode.NotFound));

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("api/rides/x")).StatusCode);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task When_patience_runs_out_a_silent_service_reads_as_unavailable()
    {
        var (http, _) = Client(TimeSpan.FromMilliseconds(200), NoAnswer);

        var response = await http.GetAsync("api/rides");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
