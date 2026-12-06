using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.Extensions.Options;

namespace BBG.Identity.Infrastructure.Security;

internal sealed class ConfiguredRoleAssignmentPolicy(IOptions<BootstrapOptions> options) : IRoleAssignmentPolicy
{
    public UserRole RoleFor(EmailAddress email) =>
        options.Value.AdminEmails.Any(a => string.Equals(a.Trim(), email.Value, StringComparison.OrdinalIgnoreCase))
            ? UserRole.Admin
            : UserRole.Member;
}
