using BBG.BuildingBlocks.Web;
using BBG.Community.Application;
using BBG.Community.Infrastructure;
using BBG.Community.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddCommunityApplication();
builder.Services.AddCommunityInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<CommunityDbContext>();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<CommunityDbContext>().Database;
    // The check alone is quicker than MigrateAsync, which locks the history table at every start.
    if ((await database.GetPendingMigrationsAsync()).Any()) await database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
