using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Members.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddMembersApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<CreateProfileCommand>, CreateProfileHandler>();
        services.AddScoped<ICommandHandler<UpdateProfileCommand>, UpdateProfileHandler>();
        services.AddScoped<ICommandHandler<AddMotorcycleCommand, Guid>, AddMotorcycleHandler>();
        services.AddScoped<ICommandHandler<RemoveMotorcycleCommand>, RemoveMotorcycleHandler>();
        services.AddScoped<IQueryHandler<GetProfileQuery, MemberProfileDto>, GetProfileHandler>();
        services.AddScoped<IQueryHandler<GetContactQuery, MemberContactDto>, GetContactHandler>();
        services.AddScoped<IQueryHandler<ListContactsQuery, Page<MemberContactDto>>, ListContactsHandler>();
        return services;
    }
}
