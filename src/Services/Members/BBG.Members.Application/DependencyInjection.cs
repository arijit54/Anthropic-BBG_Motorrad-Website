using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Members.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddMembersApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<EraseMemberDataCommand>, EraseMemberDataHandler>();
        services.AddScoped<ICommandHandler<CreateProfileCommand>, CreateProfileHandler>();
        services.AddScoped<ICommandHandler<UpdateProfileCommand>, UpdateProfileHandler>();
        services.AddScoped<ICommandHandler<AddMotorcycleCommand, Guid>, AddMotorcycleHandler>();
        services.AddScoped<ICommandHandler<RemoveMotorcycleCommand>, RemoveMotorcycleHandler>();
        services.AddScoped<ICommandHandler<UpdateShowcaseCommand>, UpdateShowcaseHandler>();
        services.AddScoped<ICommandHandler<UpdateMotorcycleCommand>, UpdateMotorcycleHandler>();
        services.AddScoped<ICommandHandler<SetMotorcyclePhotoCommand, Guid>, SetMotorcyclePhotoHandler>();
        services.AddScoped<ICommandHandler<RemoveMotorcyclePhotoCommand>, RemoveMotorcyclePhotoHandler>();
        services.AddScoped<IQueryHandler<ListBikeLogsQuery, IReadOnlyList<BikeLogDto>>, ListBikeLogsHandler>();
        services.AddScoped<ICommandHandler<ChangeBikeLogCommand, BikeLogDto>, ChangeBikeLogHandler>();
        services.AddScoped<IQueryHandler<ListDueRemindersQuery, IReadOnlyList<DueReminderDto>>, ListDueRemindersHandler>();
        services.AddScoped<IQueryHandler<GetRidingQuery, RidingDto>, GetRidingHandler>();
        services.AddScoped<ICommandHandler<SaveRideLogCommand, RidingDto>, SaveRideLogHandler>();
        services.AddScoped<ICommandHandler<RemoveRideLogCommand, RidingDto>, RemoveRideLogHandler>();
        services.AddScoped<ICommandHandler<ShowOnLeaderboardCommand>, ShowOnLeaderboardHandler>();
        services.AddScoped<IQueryHandler<GetLeaderboardQuery, IReadOnlyList<LeaderboardRowDto>>, GetLeaderboardHandler>();
        services.AddScoped<IQueryHandler<ListRidersQuery, Page<RiderCardDto>>, ListRidersHandler>();
        services.AddScoped<IQueryHandler<GetRiderQuery, RiderProfileDto>, GetRiderHandler>();
        services.AddScoped<IQueryHandler<ListRosterQuery, IReadOnlyList<RosterMemberDto>>, ListRosterHandler>();
        services.AddScoped<IQueryHandler<GetMotorcyclePhotoQuery, PhotoFileDto>, GetMotorcyclePhotoHandler>();
        services.AddScoped<IQueryHandler<GetProfileQuery, MemberProfileDto>, GetProfileHandler>();
        services.AddScoped<IQueryHandler<GetContactQuery, MemberContactDto>, GetContactHandler>();
        services.AddScoped<IQueryHandler<ListContactsQuery, Page<MemberContactDto>>, ListContactsHandler>();
        return services;
    }
}
