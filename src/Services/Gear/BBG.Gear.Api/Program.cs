using BBG.BuildingBlocks.Messaging.RabbitMQ;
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
builder.Services.AddRabbitMqMessaging(builder.Configuration); // publishes only (approval, rejection, interest → Notifications)

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<GearDbContext>().Database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
