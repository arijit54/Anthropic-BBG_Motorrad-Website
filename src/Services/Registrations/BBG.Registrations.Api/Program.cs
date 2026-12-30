using BBG.BuildingBlocks.Messaging.Hosting;
using BBG.BuildingBlocks.Web;
using BBG.Contracts.Registrations;
using BBG.Contracts.Rides;
using BBG.Registrations.Application;
using BBG.Registrations.Application.IntegrationEvents;
using BBG.Registrations.Infrastructure;
using BBG.Registrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddRegistrationsApplication();
builder.Services.AddRegistrationsInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<RegistrationsDbContext>();

builder.Services.AddMessaging(builder.Configuration)
    .Subscribe<RideRegistrationConfirmed, RideRegistrationConfirmedHandler>()
    .Subscribe<RideRegistrationWaitlisted, RideRegistrationWaitlistedHandler>()
    .Subscribe<RideRegistrationRejected, RideRegistrationRejectedHandler>()
    .Subscribe<RideCancelled, RideCancelledHandler>()
    .Subscribe<RideUpdated, RideUpdatedHandler>();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<RegistrationsDbContext>().Database;
    // The check alone is quicker than MigrateAsync, which locks the history table at every start.
    if ((await database.GetPendingMigrationsAsync()).Any()) await database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
