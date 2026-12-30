using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.Extensions.Options;

namespace BBG.Identity.Infrastructure.Security;

internal sealed class ConfiguredRoleAssignmentPolicy(IOptions<BootstrapOptions> options) : IRoleAssignmentPolicy, ICaptainList
{
    private static readonly char[] Separators = [',', ';', ' ', '\r', '\n', '\t'];

    public IReadOnlyList<EmailAddress> Emails { get; } = options.Value.AdminEmails
        .SelectMany(entry => entry.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Select(EmailAddress.Create)
        .Where(e => e.IsSuccess)
        .Select(e => e.Value)
        .Distinct()
        .ToList();

    public UserRole RoleFor(EmailAddress email) => Emails.Contains(email) ? UserRole.Admin : UserRole.Member;
}
