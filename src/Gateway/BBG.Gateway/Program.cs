using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using BBG.Gateway;
using Microsoft.AspNetCore.RateLimiting;

// API Gateway: the only public entry point for the website and the mobile app.
// It routes /api/{service}/** to the owning service and deliberately has NO route to /internal/**,
// so service-to-service endpoints are unreachable from outside. It holds no business logic.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
// Credentials are allowed for the explicit origins only: the SignalR client sends them on its negotiate request.
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// Behind an HTTPS proxy (deploy/server) every request would come from the proxy's address, so all
// visitors would share one rate-limit budget. The proxy's network is listed in ForwardedHeaders:TrustedNetworks
// and only it may say who the real client is; with no list, X-Forwarded-For is ignored entirely.
var trustedNetworks = builder.Configuration.GetSection("ForwardedHeaders:TrustedNetworks").Get<string[]>() ?? [];
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    foreach (var network in trustedNetworks)
    {
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("per-client", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // A riding group often shares one carrier-NAT address, and every phone reports its position
    // every few seconds. The budget is generous so SOS and positions are never throttled with it.
    o.AddPolicy("tracking", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 1200, Window = TimeSpan.FromMinutes(1) }));
    // One gallery page shows a few dozen thumbnails, each its own request; browsers cache them for a year after that.
    o.AddPolicy("gallery", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddHealthChecks();

builder.Services.Configure<WakeUpOptions>(builder.Configuration.GetSection(WakeUpOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<BackendWakeUp>();
// A cold service can take about a minute to answer; nothing waits for these pings.
builder.Services.AddHttpClient(BackendWakeUp.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(120));

var app = builder.Build();

if (trustedNetworks.Length > 0)
{
    app.UseForwardedHeaders();
}

// Visitor traffic (not the host's own health checks) wakes sleeping backends; see BackendWakeUp.
app.Use((context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.RequestServices.GetRequiredService<BackendWakeUp>().OnActivity();
    }

    return next(context);
});

app.UseCors();
app.UseRateLimiter();
app.MapHealthChecks("/health/live");
// The website calls this as soon as its page starts loading, so the services wake while it does.
app.MapGet("/api/wake", () => Results.NoContent());
// Where the club's offline map lies (deploy/offline-map). Riders' phones read it straight from storage.
app.MapGet("/api/offline-map", (IConfiguration config) =>
    config["OfflineMap:Url"] is { Length: > 0 } url ? Results.Ok(new { url }) : Results.NoContent());
app.MapReverseProxy();
// A sleeping gateway only starts because someone needs it: wake the backends now, without waiting for that request to arrive.
app.Lifetime.ApplicationStarted.Register(() => app.Services.GetRequiredService<BackendWakeUp>().OnActivity());
app.Run();
