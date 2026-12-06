using System.Security.Cryptography;
using System.Text;
using BBG.Identity.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.Identity.Infrastructure.Security;

/// <remarks>
/// Client ids contain '-' (registrations-service), which some hosts do not allow in environment variable
/// names; a secret configured under the same id written with '_' (registrations_service) is accepted too.
/// </remarks>
internal sealed class ConfiguredServiceClientValidator(IOptions<ServiceClientsOptions> options) : IServiceClientValidator
{
    public bool IsValid(string clientId, string clientSecret)
    {
        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret)) return false;
        var clients = options.Value.Clients;
        if (!clients.TryGetValue(clientId, out var expected) || string.IsNullOrEmpty(expected))
        {
            clients.TryGetValue(clientId.Replace('-', '_'), out expected);
        }

        if (string.IsNullOrEmpty(expected)) return false;

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(clientSecret));
    }
}
