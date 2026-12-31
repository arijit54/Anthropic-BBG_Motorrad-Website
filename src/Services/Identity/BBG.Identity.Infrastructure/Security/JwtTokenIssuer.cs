using System.Globalization;
using System.Security.Claims;
using System.Text;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BBG.Identity.Infrastructure.Security;

internal sealed class JwtTokenIssuer(IOptions<JwtIssuerOptions> options, TimeProvider clock) : ITokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken IssueForUser(UserAccount account, DateTimeOffset? signedInAt = null) => Issue(
        [
            new Claim("sub", account.Id.ToString()),
            new Claim("email", account.Email.Value),
            new Claim("name", account.DisplayName),
            new Claim("role", "member"),
            new Claim("auth_time", (signedInAt ?? clock.GetUtcNow()).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            .. account.Role == UserRole.Admin ? new[] { new Claim("role", "admin") } : []
        ],
        options.Value.UserTokenLifetime);

    public AccessToken IssueForService(string clientId) => Issue(
        [new Claim("sub", clientId), new Claim("role", "service")],
        options.Value.ServiceTokenLifetime);

    private AccessToken Issue(IEnumerable<Claim> claims, TimeSpan lifetime)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var expires = now.Add(lifetime);

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey)), SecurityAlgorithms.HmacSha256)
        });

        return new AccessToken(token, expires);
    }
}
