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
        var timeouts = ServiceCallTimeouts.From(configuration);
        builder.AddStandardResilienceHandler(o => ConfigureForInteractiveCalls(o, timeouts));
        return builder;
    }

    /// <summary>
    /// The same as <see cref="AddInternalServiceClient{TClient,TImplementation}"/>, as a named client (the
    /// service's name) for callers that talk to several services the same way: get it from
    /// <see cref="IHttpClientFactory"/>.
    /// </summary>
    public static IHttpClientBuilder AddInternalServiceClient(this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        AddServiceAuthentication(services, configuration);

        var baseUrl = configuration[$"Services:{serviceName}"]
                      ?? throw new InvalidOperationException($"Missing configuration 'Services:{serviceName}'.");

        var builder = services.AddHttpClient(serviceName, c => c.BaseAddress = new Uri(baseUrl))
            .AddHttpMessageHandler<ServiceAuthenticationHandler>();
        var timeouts = ServiceCallTimeouts.From(configuration);
        builder.AddStandardResilienceHandler(o => ConfigureForInteractiveCalls(o, timeouts));
        return builder;
    }

    /// <summary>
    /// Internal calls sit on a rider's request path, so fail fast: a short retry budget and a circuit
    /// breaker that trips after a handful of failures (the library default needs 100 calls, far more
    /// than a club-sized system sees in its 30 s window). Hosts that put idle services to sleep raise the
    /// timeouts (ServiceCalls section) so a service that is still waking up is not treated as broken.
    /// </summary>
    private static void ConfigureForInteractiveCalls(HttpStandardResilienceOptions o, ServiceCallTimeouts timeouts)
    {
        o.AttemptTimeout.Timeout = timeouts.Attempt;
        o.TotalRequestTimeout.Timeout = timeouts.Total;
        o.Retry.MaxRetryAttempts = 2;
        o.Retry.Delay = TimeSpan.FromMilliseconds(200);
        // The library requires the sampling window to be at least twice the attempt timeout.
        o.CircuitBreaker.SamplingDuration = Max(TimeSpan.FromSeconds(30), 2 * timeouts.Attempt);
        o.CircuitBreaker.MinimumThroughput = 5;
        o.CircuitBreaker.FailureRatio = 0.5;
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static void AddServiceAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ServiceAuthOptions>(configuration.GetSection(ServiceAuthOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddTransient<ServiceAuthenticationHandler>();
        if (services.Any(d => d.ServiceType == typeof(IServiceTokenProvider))) return;

        var timeouts = ServiceCallTimeouts.From(configuration);
        services.AddHttpClient(ServiceTokenProvider.HttpClientName).AddStandardResilienceHandler(o =>
        {
            if (!timeouts.Configured) return;   // library defaults (10 s per attempt, 30 s in all)
            o.AttemptTimeout.Timeout = timeouts.Attempt;
            o.TotalRequestTimeout.Timeout = timeouts.Total;
            o.CircuitBreaker.SamplingDuration = Max(o.CircuitBreaker.SamplingDuration, 2 * timeouts.Attempt);
        });
        services.AddSingleton<IServiceTokenProvider, ServiceTokenProvider>();
    }
}
