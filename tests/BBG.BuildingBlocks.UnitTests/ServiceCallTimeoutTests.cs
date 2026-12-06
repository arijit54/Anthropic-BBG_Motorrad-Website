using BBG.BuildingBlocks.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.UnitTests;

public class ServiceCallTimeoutTests
{
    public interface IRides;
    public sealed class RidesClient(HttpClient http) : IRides { public HttpClient Http { get; } = http; }

    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        settings["Services:Rides"] = "https://rides.example/";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInternalServiceClient<IRides, RidesClient>(configuration, "Rides");
        return services.BuildServiceProvider();
    }

    private static HttpStandardResilienceOptions Options(ServiceProvider sp, string name) =>
        sp.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get($"{name}-standard");

    [Fact]
    public void Defaults_fail_fast()
    {
        using var sp = Build([]);
        _ = sp.GetRequiredService<IRides>();   // building the pipeline validates the options

        var o = Options(sp, nameof(IRides));
        Assert.Equal(TimeSpan.FromSeconds(2), o.AttemptTimeout.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(5), o.TotalRequestTimeout.Timeout);
    }

    [Fact]
    public void Cold_start_timeouts_are_applied_and_valid()
    {
        using var sp = Build(new() { ["ServiceCalls:AttemptTimeoutSeconds"] = "70", ["ServiceCalls:TotalTimeoutSeconds"] = "100" });

        _ = sp.GetRequiredService<IRides>();
        _ = sp.GetRequiredService<IHttpClientFactory>().CreateClient("bbg-service-token");

        var o = Options(sp, nameof(IRides));
        Assert.Equal(TimeSpan.FromSeconds(70), o.AttemptTimeout.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(100), o.TotalRequestTimeout.Timeout);
        Assert.True(o.CircuitBreaker.SamplingDuration >= TimeSpan.FromSeconds(140));
        Assert.Equal(TimeSpan.FromSeconds(70), Options(sp, "bbg-service-token").AttemptTimeout.Timeout);
    }
}
