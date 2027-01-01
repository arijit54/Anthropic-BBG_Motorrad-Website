using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Tracking.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddTrackingApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<EraseMemberDataCommand>, EraseMemberDataHandler>();
        services.AddScoped<ICommandHandler<StartLiveSessionCommand, RideSessionDto>, StartLiveSessionHandler>();
        services.AddScoped<ICommandHandler<EndLiveSessionCommand, RideSessionDto>, EndLiveSessionHandler>();
        services.AddScoped<ICommandHandler<ReportPositionsCommand, PositionsAccepted>, ReportPositionsHandler>();
        services.AddScoped<ICommandHandler<FindOverdueRidersCommand, int>, FindOverdueRidersHandler>();
        services.AddScoped<ICommandHandler<StopSharingCommand>, StopSharingHandler>();
        services.AddScoped<ICommandHandler<RaiseSosCommand, SosAlertDto>, RaiseSosHandler>();
        services.AddScoped<ICommandHandler<AcknowledgeSosCommand, SosAlertDto>, AcknowledgeSosHandler>();
        services.AddScoped<ICommandHandler<ResolveSosCommand, SosAlertDto>, ResolveSosHandler>();
        services.AddScoped<IQueryHandler<GetLiveRideQuery, LiveRideDto>, GetLiveRideHandler>();
        services.AddScoped<ICommandHandler<ShareMyRideCommand>, ShareMyRideHandler>();
        services.AddScoped<ICommandHandler<StopSharingMyRideCommand>, StopSharingMyRideHandler>();
        services.AddScoped<IQueryHandler<GetRidersOutQuery, IReadOnlyList<RiderOutDto>>, GetRidersOutHandler>();
        return services;
    }
}
