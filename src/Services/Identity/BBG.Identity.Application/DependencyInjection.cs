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
        services.AddScoped<AccountEraser>();
        services.AddScoped<IQueryHandler<ListAccountsQuery, AccountPageDto>, ListAccountsHandler>();
        services.AddScoped<ICommandHandler<RemoveRiderCommand>, RemoveRiderHandler>();
        services.AddScoped<ICommandHandler<SetCaptainCommand>, SetCaptainHandler>();
        services.AddScoped<ICommandHandler<PromoteCaptainsCommand, int>, PromoteCaptainsHandler>();
        services.AddScoped<ICommandHandler<DeleteAccountCommand>, DeleteAccountHandler>();
        services.AddScoped<ICommandHandler<RegisterUserCommand, AuthResult>, RegisterUserHandler>();
        services.AddScoped<ICommandHandler<LoginCommand, AuthResult>, LoginHandler>();
        services.AddScoped<ICommandHandler<RenewSessionCommand, AuthResult>, RenewSessionHandler>();
        services.AddScoped<ICommandHandler<IssueServiceTokenCommand, AccessToken>, IssueServiceTokenHandler>();

        services.AddScoped<AccountEmails>();
        services.AddScoped<IQueryHandler<GetMyAccountQuery, AccountDto>, GetMyAccountHandler>();
        services.AddScoped<ICommandHandler<VerifyEmailCommand>, VerifyEmailHandler>();
        services.AddScoped<ICommandHandler<ResendVerificationCommand>, ResendVerificationHandler>();
        services.AddScoped<ICommandHandler<RequestPasswordResetCommand>, RequestPasswordResetHandler>();
        services.AddScoped<ICommandHandler<ResetPasswordCommand, AuthResult>, ResetPasswordHandler>();
        services.AddScoped<ICommandHandler<ChangePasswordCommand>, ChangePasswordHandler>();
        return services;
    }
}
