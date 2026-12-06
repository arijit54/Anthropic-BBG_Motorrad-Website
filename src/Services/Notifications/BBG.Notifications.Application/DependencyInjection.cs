using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Notifications.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationsApplication(this IServiceCollection services)
    {
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        services.AddScoped<INotificationChannel, InAppNotificationChannel>();
        services.AddScoped<INotificationChannel, EmailNotificationChannel>();

        services.AddScoped<IQueryHandler<ListMyNotificationsQuery, IReadOnlyList<NotificationDto>>, ListMyNotificationsHandler>();
        services.AddScoped<ICommandHandler<MarkNotificationReadCommand>, MarkNotificationReadHandler>();
        return services;
    }
}
