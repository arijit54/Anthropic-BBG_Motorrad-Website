using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

public sealed class Motorcycle
{
    public const int MaxNicknameLength = 40;
    public const int MaxStoryLength = 400;

    private Motorcycle() { } // EF Core

    internal Motorcycle(Details details)
    {
        Id = Guid.NewGuid();
        Apply(details);
    }

    public Guid Id { get; private set; }
    public string Make { get; private set; } = string.Empty;
    public string Model { get; private set; } = string.Empty;
    public int Year { get; private set; }
    public string? RegistrationNumber { get; private set; }

    /// <summary>What the rider calls the bike, e.g. "Black Pearl".</summary>
    public string? Nickname { get; private set; }

    /// <summary>A few lines about the bike: its build, its best ride.</summary>
    public string? Story { get; private set; }

    /// <summary>The bike's photo in the showcase; its bytes are kept apart, in <see cref="MotorcyclePhoto"/>.</summary>
    public Guid? PhotoId { get; private set; }
    public int PhotoWidth { get; private set; }
    public int PhotoHeight { get; private set; }

    internal void Apply(Details details)
    {
        Make = details.Make;
        Model = details.Model;
        Year = details.Year;
        RegistrationNumber = details.RegistrationNumber;
        Nickname = details.Nickname;
        Story = details.Story;
    }

    internal void SetPhoto(Guid? photoId, int width, int height)
    {
        PhotoId = photoId;
        PhotoWidth = photoId is null ? 0 : width;
        PhotoHeight = photoId is null ? 0 : height;
    }

    /// <summary>A bike's details, checked once for both adding and editing.</summary>
    internal sealed record Details(string Make, string Model, int Year, string? RegistrationNumber, string? Nickname, string? Story)
    {
        public static Result<Details> Create(
            string make, string model, int year, string? registrationNumber, string? nickname, string? story, DateTimeOffset now)
        {
            make = make?.Trim() ?? string.Empty;
            model = model?.Trim() ?? string.Empty;
            registrationNumber = string.IsNullOrWhiteSpace(registrationNumber) ? null : registrationNumber.Trim().ToUpperInvariant();
            nickname = string.IsNullOrWhiteSpace(nickname) ? null : nickname.Trim();
            story = string.IsNullOrWhiteSpace(story) ? null : story.Trim().Replace("\r\n", "\n");

            if (make.Length is 0 or > 60 || model.Length is 0 or > 60) return MemberErrors.InvalidMotorcycle;
            if (year < 1900 || year > now.Year + 1) return MemberErrors.InvalidModelYear;
            if (registrationNumber is { Length: > 20 }) return MemberErrors.InvalidMotorcycle;
            if (nickname is { Length: > MaxNicknameLength }) return MemberErrors.InvalidNickname;
            if (story is { Length: > MaxStoryLength }) return MemberErrors.InvalidBikeStory;

            return new Details(make, model, year, registrationNumber, nickname, story);
        }
    }
}
