using System.Security.Claims;

namespace BBG.BuildingBlocks.Web.Security;

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimNames.Subject), out var id)
            ? id
            : throw new InvalidOperationException("The authenticated principal has no valid 'sub' claim.");

    public static string GetEmail(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimNames.Email) ?? throw new InvalidOperationException("The authenticated principal has no 'email' claim.");
}
