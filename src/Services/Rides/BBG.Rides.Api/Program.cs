using BBG.BuildingBlocks.Messaging.RabbitMQ;
using BBG.BuildingBlocks.Web;
using BBG.Contracts.Registrations;
using BBG.Rides.Application;
using BBG.Rides.Application.IntegrationEvents;
using BBG.Rides.Infrastructure;
using BBG.Rides.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddRidesApplication();
builder.Services.AddRidesInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<RidesDbContext>();

builder.Services.AddRabbitMqMessaging(builder.Configuration)
    .Subscribe<RideRegistrationSubmitted, RideRegistrationSubmittedHandler>()
    .Subscribe<RideRegistrationCancelled, RideRegistrationCancelledHandler>();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<RidesDbContext>().Database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
