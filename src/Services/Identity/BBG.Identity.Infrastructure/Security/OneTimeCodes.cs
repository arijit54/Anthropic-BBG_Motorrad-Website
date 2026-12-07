using System.Security.Cryptography;
using System.Text;
using BBG.Identity.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace BBG.Identity.Infrastructure.Security;

/// <summary>256-bit random codes, URL-safe; stored as SHA-256 hashes (the codes are random, so no salt is needed).</summary>
internal sealed class OneTimeCodeGenerator : IOneTimeCodeGenerator
{
    public OneTimeCode Create()
    {
        var code = Base64Url(RandomNumberGenerator.GetBytes(32));
        return new OneTimeCode(code, HashOf(code));
    }

    public string HashOf(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed class AccountLinksOptions
{
    public const string SectionName = "AccountLinks";

    /// <summary>The website's public address; the links in account e-mails open its pages.</summary>
    public string WebsiteUrl { get; set; } = "http://localhost:5200";
}

internal sealed class WebsiteAccountLinks(IOptions<AccountLinksOptions> options) : IAccountLinks
{
    public string VerifyEmail(string code) => $"{Base}/verify-email?token={Uri.EscapeDataString(code)}";
    public string ResetPassword(string code) => $"{Base}/reset-password?token={Uri.EscapeDataString(code)}";

    private string Base => options.Value.WebsiteUrl.TrimEnd('/');
}
