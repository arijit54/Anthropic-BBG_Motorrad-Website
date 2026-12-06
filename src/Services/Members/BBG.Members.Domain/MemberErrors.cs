using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

public static class MemberErrors
{
    public static readonly Error NotFound = Error.NotFound("members.not_found", "Member profile not found.");
    public static readonly Error AlreadyExists = Error.Conflict("members.already_exists", "A profile already exists for this account.");
    public static readonly Error InvalidName = Error.Validation("members.invalid_name", "Full name must be 2-120 characters.");
    public static readonly Error InvalidPhone = Error.Validation("members.invalid_phone", "Phone number must be 7-20 characters of digits, spaces, '+' or '-'.");
    public static readonly Error InvalidCity = Error.Validation("members.invalid_city", "City must be at most 80 characters.");
    public static readonly Error InvalidMotorcycle = Error.Validation("members.invalid_motorcycle", "Make and model are required (max 60 characters each).");
    public static readonly Error InvalidModelYear = Error.Validation("members.invalid_model_year", "Model year is out of range.");
    public static readonly Error MotorcycleLimit = Error.Validation("members.motorcycle_limit", $"A member can register at most {Member.MaxMotorcycles} motorcycles.");
    public static readonly Error MotorcycleNotFound = Error.NotFound("members.motorcycle_not_found", "Motorcycle not found in your garage.");
}
