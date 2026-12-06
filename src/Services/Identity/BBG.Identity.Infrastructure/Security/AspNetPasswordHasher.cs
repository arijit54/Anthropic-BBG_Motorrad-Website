using BBG.Identity.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace BBG.Identity.Infrastructure.Security;

/// <summary>Adapter over ASP.NET Core Identity's PBKDF2 hasher (versioned format, safe to upgrade).</summary>
internal sealed class AspNetPasswordHasher : IPasswordHasher
{
    private static readonly object User = new();
    private readonly PasswordHasher<object> _inner = new();

    public string Hash(string password) => _inner.HashPassword(User, password);

    public bool Verify(string hash, string password) =>
        _inner.VerifyHashedPassword(User, hash, password) != PasswordVerificationResult.Failed;
}
