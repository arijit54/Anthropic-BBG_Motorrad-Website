using BBG.BuildingBlocks.Web;
using BBG.Members.Application;
using BBG.Members.Infrastructure;
using BBG.Members.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(typeof(Program).Assembly);
builder.Services.AddMembersApplication();
builder.Services.AddMembersInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<MembersDbContext>();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<MembersDbContext>().Database.MigrateAsync();
}

app.MapServiceDefaults();
app.Run();

public partial class Program;
