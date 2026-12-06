using System.Net.Mail;
using BBG.BuildingBlocks.Common.Results;

namespace BBG.Identity.Domain;

public sealed record EmailAddress
{
    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    public static Result<EmailAddress> Create(string? raw)
    {
        var candidate = raw?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(candidate) || candidate.Length > 254 || !MailAddress.TryCreate(candidate, out var parsed) || parsed.Address != candidate)
        {
            return IdentityErrors.InvalidEmail;
        }

        return new EmailAddress(candidate);
    }

    /// <summary>For persistence rehydration only; the value was validated when first stored.</summary>
    public static EmailAddress FromTrusted(string value) => new(value);

    public override string ToString() => Value;
}
