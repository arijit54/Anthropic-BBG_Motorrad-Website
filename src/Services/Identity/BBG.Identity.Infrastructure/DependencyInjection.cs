using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Infrastructure.Persistence;
using BBG.Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
        services.AddSingleton<IRoleAssignmentPolicy, ConfiguredRoleAssignmentPolicy>();
        return services;
    }
}
