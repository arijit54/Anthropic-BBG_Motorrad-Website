using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Http;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Infrastructure.Clients;
using BBG.Notifications.Infrastructure.Email;
using BBG.Notifications.Infrastructure.Persistence;
using BBG.Notifications.Infrastructure.Push;
using BBG.Notifications.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.Notifications.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<NotificationsDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("NotificationsDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "notifications")));
        services.AddScoped<IMemberDataEraser, MemberDataEraser>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<NotificationsDbContext>());
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationReadModel, NotificationReadModel>();
        services.AddScoped<IPushDeviceRepository, PushDeviceRepository>();

        services.AddInternalServiceClient<IMemberContactDirectory, MembersRestClient>(configuration, "Members");
        services.AddInternalServiceClient<IBikeReminderSource, BikeRemindersRestClient>(configuration, "Members");
        services.AddHostedService<BikeReminderWatch>();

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

        services.AddScoped<IAppReleaseRepository, AppReleaseRepository>();
        services.Configure<AppReleaseOptions>(configuration.GetSection(AppReleaseOptions.SectionName));
        services.AddHttpClient<IAppReleaseSource, GitHubAppReleaseSource>(c => (c.Timeout, c.MaxResponseContentBufferSize) = (TimeSpan.FromSeconds(15), 64 * 1024))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        AddPush(services, configuration);
        return services;
    }

    /// <summary>One sender per platform that has credentials; in development, a logging stand-in for the rest.</summary>
    private static void AddPush(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(PushOptions.SectionName);
        services.Configure<PushOptions>(section);
        var options = section.Get<PushOptions>() ?? new PushOptions();
        services.AddSingleton<IPushConfiguration, PushConfiguration>();

        if (options.Fcm.IsConfigured)
        {
            services.AddSingleton<IFcmAccessTokenSource, GoogleServiceAccountTokenSource>();
            services.AddHttpClient<IPushSender, FcmPushSender>("push-fcm", c => c.BaseAddress = new Uri("https://fcm.googleapis.com/"))
                .AddStandardResilienceHandler(r => r.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15));
        }
        else if (options.LogWhenNotConfigured)
        {
            services.AddSingleton<IPushSender>(sp => new LoggingPushSender(PushPlatform.Fcm, sp.GetRequiredService<ILogger<LoggingPushSender>>()));
        }

        if (options.WebPush.IsConfigured)
        {
            services.AddHttpClient<IPushSender, WebPushSender>("push-webpush")
                .AddStandardResilienceHandler(r => r.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15));
        }
        else if (options.LogWhenNotConfigured)
        {
            services.AddSingleton<IPushSender>(sp => new LoggingPushSender(PushPlatform.WebPush, sp.GetRequiredService<ILogger<LoggingPushSender>>()));
        }

        if (options.Apns.IsConfigured)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<ApnsTokenSigner>();
            // APNs speaks HTTP/2 only.
            services.AddHttpClient<IPushSender, ApnsPushSender>("push-apns", c =>
                {
                    c.BaseAddress = new Uri(options.Apns.Host);
                    c.DefaultRequestVersion = System.Net.HttpVersion.Version20;
                    c.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;
                })
                .AddStandardResilienceHandler(r => r.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15));
        }
        else if (options.LogWhenNotConfigured)
        {
            services.AddSingleton<IPushSender>(sp => new LoggingPushSender(PushPlatform.Apns, sp.GetRequiredService<ILogger<LoggingPushSender>>()));
        }
    }
}
