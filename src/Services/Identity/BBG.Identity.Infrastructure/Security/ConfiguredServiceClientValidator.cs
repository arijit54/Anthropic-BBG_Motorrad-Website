using System.Security.Cryptography;
using System.Text;
using BBG.Identity.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.Identity.Infrastructure.Security;

internal sealed class ConfiguredServiceClientValidator(IOptions<ServiceClientsOptions> options) : IServiceClientValidator
{
    public bool IsValid(string clientId, string clientSecret)
    {
        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret)) return false;
        if (!options.Value.Clients.TryGetValue(clientId, out var expected) || string.IsNullOrEmpty(expected)) return false;

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(clientSecret));
    }
}
