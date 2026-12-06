using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Http;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Infrastructure.Clients;
using BBG.Notifications.Infrastructure.Email;
using BBG.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Notifications.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<NotificationsDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("NotificationsDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "notifications")));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<NotificationsDbContext>());
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationReadModel, NotificationReadModel>();

        services.AddInternalServiceClient<IMemberContactDirectory, MembersRestClient>(configuration, "Members");

        var emailSection = configuration.GetSection(EmailOptions.SectionName);
        services.Configure<EmailOptions>(emailSection);
        var provider = emailSection.GetValue<string>(nameof(EmailOptions.Provider)) ?? "Log";
        if (provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, LoggingEmailSender>();
        }

        return services;
    }
}
