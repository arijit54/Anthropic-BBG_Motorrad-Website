using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.Extensions.Options;

namespace BBG.Identity.Infrastructure.Security;

internal sealed class ConfiguredRoleAssignmentPolicy(IOptions<BootstrapOptions> options) : IRoleAssignmentPolicy
{
    private static readonly char[] Separators = [',', ';', ' '];

    public UserRole RoleFor(EmailAddress email) =>
        options.Value.AdminEmails
            .SelectMany(entry => entry.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Any(a => string.Equals(a, email.Value, StringComparison.OrdinalIgnoreCase))
            ? UserRole.Admin
            : UserRole.Member;
}
