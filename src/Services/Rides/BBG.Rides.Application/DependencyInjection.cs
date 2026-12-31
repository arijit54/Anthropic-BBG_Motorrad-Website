using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Rides.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddRidesApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<ScheduleRideCommand, Guid>, ScheduleRideHandler>();
        services.AddScoped<ICommandHandler<UpdateRideCommand>, UpdateRideHandler>();
        services.AddScoped<ICommandHandler<CancelRideCommand>, CancelRideHandler>();
        services.AddScoped<ICommandHandler<SetRidePosterCommand, PosterDto>, SetRidePosterHandler>();
        services.AddScoped<ICommandHandler<RemoveRidePosterCommand>, RemoveRidePosterHandler>();
        services.AddScoped<IQueryHandler<GetRidePosterQuery, PosterFileDto>, GetRidePosterHandler>();
        services.AddScoped<IRoutePlanning, RoutePlanning>();
        services.AddScoped<IQueryHandler<PreviewRouteQuery, RoutePlanDto>, PreviewRouteHandler>();
        services.AddScoped<IQueryHandler<SearchPlacesQuery, IReadOnlyList<PlaceDto>>, SearchPlacesHandler>();
        services.AddScoped<IQueryHandler<NamePlaceQuery, PlaceDto>, NamePlaceHandler>();
        services.AddScoped<IQueryHandler<GetRideQuery, RideDetailsDto>, GetRideHandler>();
        services.AddScoped<IQueryHandler<GetRideClimbQuery, RideClimbDto>, GetRideClimbHandler>();
        services.AddScoped<IQueryHandler<ListUpcomingRidesQuery, IReadOnlyList<RideSummaryDto>>, ListUpcomingRidesHandler>();
        return services;
    }
}
