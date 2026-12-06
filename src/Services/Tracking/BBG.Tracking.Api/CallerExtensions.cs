using System.Security.Claims;
using BBG.BuildingBlocks.Web.Security;
using BBG.Tracking.Application.Abstractions;

namespace BBG.Tracking.Api;

internal static class CallerExtensions
{
    public static Caller ToCaller(this ClaimsPrincipal user) =>
        new(user.GetUserId(), user.FindFirstValue(ClaimNames.Name) ?? "Rider", user.IsInRole(Roles.Admin));
}
