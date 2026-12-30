using BBG.BuildingBlocks.Messaging.Hosting;
using BBG.BuildingBlocks.Web;
using BBG.Tracking.Api.Realtime;
using BBG.Tracking.Application;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Infrastructure;
using BBG.Tracking.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddTrackingApplication();
builder.Services.AddTrackingInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<TrackingDbContext>();

// Publishes SosRaised / SosResolved (via the outbox). Tracking consumes no events.
builder.Services.AddMessaging(builder.Configuration);

builder.Services.AddSignalR();
builder.Services.AddSingleton<ILiveRideFeed, SignalRLiveRideFeed>();

// Browsers cannot set headers on a WebSocket, so SignalR sends the access token in the query string.
// Accept it there for the hub only.
builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
{
    o.Events ??= new JwtBearerEvents();
    o.Events.OnMessageReceived = context =>
    {
        if (context.HttpContext.Request.Path.StartsWithSegments(TrackingHub.Path)
            && context.Request.Query["access_token"] is { Count: > 0 } token)
        {
            context.Token = token;
        }
        return Task.CompletedTask;
    };
});

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<TrackingDbContext>().Database;
    // The check alone is quicker than MigrateAsync, which locks the history table at every start.
    if ((await database.GetPendingMigrationsAsync()).Any()) await database.MigrateAsync();
}

app.MapServiceDefaults();
app.MapHub<TrackingHub>(TrackingHub.Path);
app.Run();

public partial class Program;
