using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Identity.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordPolicy, DefaultPasswordPolicy>();
        services.AddScoped<ICommandHandler<RegisterUserCommand, AuthResult>, RegisterUserHandler>();
        services.AddScoped<ICommandHandler<LoginCommand, AuthResult>, LoginHandler>();
        services.AddScoped<ICommandHandler<IssueServiceTokenCommand, AccessToken>, IssueServiceTokenHandler>();
        return services;
    }
}
