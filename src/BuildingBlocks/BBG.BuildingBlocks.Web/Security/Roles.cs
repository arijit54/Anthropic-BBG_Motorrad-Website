namespace BBG.BuildingBlocks.Web.Security;

public static class Roles
{
    public const string Member = "member";
    /// <summary>Ride captains / organisers of the club.</summary>
    public const string Admin = "admin";
    /// <summary>A machine identity used for service-to-service REST calls.</summary>
    public const string Service = "service";
}

public static class Policies
{
    public const string Admin = "admin";
    public const string Service = "service";
}

public static class ClaimNames
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";
}
