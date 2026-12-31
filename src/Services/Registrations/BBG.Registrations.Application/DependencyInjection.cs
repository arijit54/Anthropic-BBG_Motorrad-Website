using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Registrations.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddRegistrationsApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<EraseMemberDataCommand>, EraseMemberDataHandler>();
        services.AddScoped<ICommandHandler<SubmitRegistrationCommand, RegistrationDto>, SubmitRegistrationHandler>();
        services.AddScoped<ICommandHandler<CancelRegistrationCommand>, CancelRegistrationHandler>();
        services.AddScoped<IQueryHandler<GetMyRegistrationQuery, RegistrationDto>, GetMyRegistrationHandler>();
        services.AddScoped<IQueryHandler<ListMyRegistrationsQuery, IReadOnlyList<RegistrationDto>>, ListMyRegistrationsHandler>();
        services.AddScoped<IQueryHandler<ListConfirmedRidersQuery, IReadOnlyList<Guid>>, ListConfirmedRidersHandler>();
        services.AddScoped<IQueryHandler<GetRideRosterQuery, RideRosterDto>, GetRideRosterHandler>();
        services.AddScoped<IQueryHandler<GetClubRidesLeaderboardQuery, IReadOnlyList<LeaderboardRowDto>>, GetClubRidesLeaderboardHandler>();
        return services;
    }
}
