using System.Security.Claims;

namespace BBG.Web.UI.Auth;

public static class SignedInRider
{
    /// <summary>The signed-in rider's id; null when nobody is.</summary>
    public static Guid? MemberId(this ClaimsPrincipal user) => Guid.TryParse(user.FindFirst("sub")?.Value, out var id) ? id : null;
}
