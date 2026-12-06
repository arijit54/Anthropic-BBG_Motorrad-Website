using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;

namespace BBG.BuildingBlocks.Http;

public static class DependencyInjection
{
    /// <summary>
    /// Registers a typed REST client for another service: base address from configuration
    /// ("Services:{name}"), machine-token authentication, and the standard resilience pipeline
    /// (timeout, retry with jitter, circuit breaker) so one slow service cannot cascade.
    /// </summary>
    public static IHttpClientBuilder AddInternalServiceClient<TClient, TImplementation>(
        this IServiceCollection services, IConfiguration configuration, string serviceName)
        where TClient : class
        where TImplementation : class, TClient
    {
        AddServiceAuthentication(services, configuration);

        var baseUrl = configuration[$"Services:{serviceName}"]
                      ?? throw new InvalidOperationException($"Missing configuration 'Services:{serviceName}'.");

        var builder = services.AddHttpClient<TClient, TImplementation>(c => c.BaseAddress = new Uri(baseUrl))
            .AddHttpMessageHandler<ServiceAuthenticationHandler>();
        builder.AddStandardResilienceHandler(ConfigureForInteractiveCalls);
        return builder;
    }

    /// <summary>
    /// Internal calls sit on a rider's request path, so fail fast: a short retry budget and a circuit
    /// breaker that trips after a handful of failures (the library default needs 100 calls, far more
    /// than a club-sized system sees in its 30 s window).
    /// </summary>
    private static void ConfigureForInteractiveCalls(HttpStandardResilienceOptions o)
    {
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
        o.Retry.MaxRetryAttempts = 2;
        o.Retry.Delay = TimeSpan.FromMilliseconds(200);
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
        o.CircuitBreaker.MinimumThroughput = 5;
        o.CircuitBreaker.FailureRatio = 0.5;
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
    }

    private static void AddServiceAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ServiceAuthOptions>(configuration.GetSection(ServiceAuthOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddTransient<ServiceAuthenticationHandler>();
        if (services.Any(d => d.ServiceType == typeof(IServiceTokenProvider))) return;

        services.AddHttpClient(ServiceTokenProvider.HttpClientName).AddStandardResilienceHandler();
        services.AddSingleton<IServiceTokenProvider, ServiceTokenProvider>();
    }
}
