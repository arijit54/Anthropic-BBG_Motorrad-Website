using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.Notifications.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationsApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<EraseMemberDataCommand>, EraseMemberDataHandler>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        // Order matters: the dispatcher runs channels in this order, so urgent pushes go out first.
        services.AddScoped<PushNotificationChannel>();
        services.AddScoped<INotificationChannel>(sp => sp.GetRequiredService<PushNotificationChannel>());
        services.AddScoped<INotificationChannel, InAppNotificationChannel>();
        services.AddScoped<INotificationChannel, EmailNotificationChannel>();
        services.AddScoped<BikeReminderNotifier>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SosRinger>();
        services.AddHostedService(sp => sp.GetRequiredService<SosRinger>());

        services.AddScoped<IQueryHandler<ListMyNotificationsQuery, IReadOnlyList<NotificationDto>>, ListMyNotificationsHandler>();
        services.AddScoped<ICommandHandler<MarkNotificationReadCommand>, MarkNotificationReadHandler>();
        services.AddScoped<ICommandHandler<RegisterPushDeviceCommand>, RegisterPushDeviceHandler>();
        services.AddScoped<ICommandHandler<UnregisterPushDeviceCommand>, UnregisterPushDeviceHandler>();
        services.AddScoped<ICommandHandler<AnnounceAppReleaseCommand>, AnnounceAppReleaseHandler>();
        services.AddScoped<IQueryHandler<GetPushConfigQuery, PushConfigDto>, GetPushConfigHandler>();
        return services;
    }
}
