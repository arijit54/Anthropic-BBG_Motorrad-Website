using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Identity.Application.Abstractions;
using BBG.BuildingBlocks.Http;
using BBG.Identity.Infrastructure.Erasure;
using BBG.Identity.Infrastructure.Persistence;
using BBG.Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BBG.Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<IdentityDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("IdentityDb"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", "identity")));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<IdentityDbContext>());
        services.AddScoped<IUserAccountRepository, UserAccountRepository>();
        services.AddScoped<IAccountTokenRepository, AccountTokenRepository>();
        services.AddEfCoreOutbox<IdentityDbContext>(configuration);

        services.Configure<AccountLinksOptions>(configuration.GetSection(AccountLinksOptions.SectionName));
        services.AddSingleton<IOneTimeCodeGenerator, OneTimeCodeGenerator>();
        services.AddSingleton<IAccountLinks, WebsiteAccountLinks>();

        services.Configure<JwtIssuerOptions>(configuration.GetSection(JwtIssuerOptions.SectionName));
        services.Configure<ServiceClientsOptions>(configuration.GetSection(ServiceClientsOptions.SectionName));
        services.Configure<BootstrapOptions>(configuration.GetSection(BootstrapOptions.SectionName));

        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
        services.AddSingleton<IServiceClientValidator, ConfiguredServiceClientValidator>();
        services.AddSingleton<ConfiguredRoleAssignmentPolicy>();
        services.AddSingleton<IRoleAssignmentPolicy>(sp => sp.GetRequiredService<ConfiguredRoleAssignmentPolicy>());
        services.AddSingleton<ICaptainList>(sp => sp.GetRequiredService<ConfiguredRoleAssignmentPolicy>());
        services.AddHostedService<CaptainPromotion>();

        // Account deletion: Identity asks every service to erase the member, with a service token it signs itself.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IServiceTokenProvider, SelfIssuedServiceTokens>();
        // A service without an address (e.g. a deployment not updated yet) makes deletion answer "try again", not Identity fail to start.
        foreach (var (service, _) in ServiceDataErasure.Targets.Where(t => !string.IsNullOrWhiteSpace(configuration[$"Services:{t.Service}"])))
        {
            services.AddInternalServiceClient(configuration, service);
        }
        services.AddScoped<IMemberDataErasure, ServiceDataErasure>();
        return services;
    }
}
