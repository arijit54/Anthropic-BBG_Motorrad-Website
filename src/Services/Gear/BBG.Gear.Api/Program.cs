using BBG.BuildingBlocks.Messaging.Hosting;
using BBG.BuildingBlocks.Web;
using BBG.Gear.Application;
using BBG.Gear.Infrastructure;
using BBG.Gear.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddGearApplication();
builder.Services.AddGearInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<GearDbContext>();
builder.Services.AddMessaging(builder.Configuration); // publishes only (approval, rejection, interest → Notifications)

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<GearDbContext>().Database;
    // The check alone is quicker than MigrateAsync, which locks the history table at every start.
    if ((await database.GetPendingMigrationsAsync()).Any()) await database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
