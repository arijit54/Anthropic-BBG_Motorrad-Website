using BBG.BuildingBlocks.Messaging.Hosting;
using BBG.BuildingBlocks.Web;
using BBG.Identity.Application;
using BBG.Identity.Infrastructure;
using BBG.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddIdentityApplication();
builder.Services.AddIdentityInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<IdentityDbContext>();

// Publishes only (the outbox hands account e-mails to the broker for Notifications); subscribes to nothing.
builder.Services.AddMessaging(builder.Configuration);

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database;
    // The check alone is quicker than MigrateAsync, which locks the history table at every start.
    if ((await database.GetPendingMigrationsAsync()).Any()) await database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
