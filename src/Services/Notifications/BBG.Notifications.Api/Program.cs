using BBG.BuildingBlocks.Messaging.Hosting;
using BBG.BuildingBlocks.Web;
using BBG.Contracts.Gear;
using BBG.Contracts.Identity;
using BBG.Contracts.Registrations;
using BBG.Contracts.Rides;
using BBG.Contracts.Tracking;
using BBG.Notifications.Application;
using BBG.Notifications.Application.IntegrationEvents;
using BBG.Notifications.Infrastructure;
using BBG.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddNotificationsApplication();
builder.Services.AddNotificationsInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<NotificationsDbContext>();

builder.Services.AddMessaging(builder.Configuration)
    .Subscribe<RideRegistrationConfirmed, RegistrationConfirmedNotifier>()
    .Subscribe<RideRegistrationWaitlisted, RegistrationWaitlistedNotifier>()
    .Subscribe<RideRegistrationRejected, RegistrationRejectedNotifier>()
    .Subscribe<RideScheduled, RideScheduledNotifier>()
    .Subscribe<RideCancelled, RideCancelledNotifier>()
    .Subscribe<RideUpdated, RideUpdatedNotifier>()
    .Subscribe<SosRaised, SosRaisedNotifier>()
    .Subscribe<SosAcknowledged, SosAcknowledgedNotifier>()
    .Subscribe<SosResolved, SosResolvedNotifier>()
    .Subscribe<RidersOverdue, RidersOverdueNotifier>()
    .Subscribe<RiderBackInContact, RiderBackInContactNotifier>()
    .Subscribe<EmailVerificationRequested, EmailVerificationSender>()
    .Subscribe<PasswordResetRequested, PasswordResetSender>()
    .Subscribe<PasswordChanged, PasswordChangedSender>()
    .Subscribe<GearListingApproved, GearListingApprovedNotifier>()
    .Subscribe<GearListingRejected, GearListingRejectedNotifier>()
    .Subscribe<GearInterestShown, GearInterestNotifier>();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Database;
    // The check alone is quicker than MigrateAsync, which locks the history table at every start.
    if ((await database.GetPendingMigrationsAsync()).Any()) await database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
