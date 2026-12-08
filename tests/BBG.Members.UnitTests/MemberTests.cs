using BBG.Members.Domain;
using BBG.Testing;

namespace BBG.Members.UnitTests;

public class MemberTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 1, 1);

    private static Member NewMember() =>
        Member.Create(Guid.NewGuid(), "Rider@BBG.example", "Asha Rao", "+91 98450 00000", "Bengaluru", "asha-rao", Clock.Now).Value;

    [Fact]
    public void Create_normalises_email() => Assert.Equal("rider@bbg.example", NewMember().Email);

    [Theory]
    [InlineData("A", "+91 98450 00000", "members.invalid_name")]
    [InlineData("Asha Rao", "12ab", "members.invalid_phone")]
    public void Create_validates_profile(string name, string phone, string expectedCode)
    {
        var result = Member.Create(Guid.NewGuid(), "a@b.example", name, phone, null, "rider", Clock.Now);
        Assert.Equal(expectedCode, result.Error.Code);
    }

    [Fact]
    public void Garage_validates_year_and_limit()
    {
        var member = NewMember();
        Assert.Equal(MemberErrors.InvalidModelYear, member.AddMotorcycle("Royal Enfield", "Himalayan", Clock.Now.Year + 2, null, Clock.Now).Error);

        for (var i = 0; i < Member.MaxMotorcycles; i++)
        {
            Assert.True(member.AddMotorcycle("BMW", $"R 1250 GS #{i}", 2022, null, Clock.Now).IsSuccess);
        }

        Assert.Equal(MemberErrors.MotorcycleLimit, member.AddMotorcycle("KTM", "390 Adventure", 2023, null, Clock.Now).Error);
    }

    [Fact]
    public void RemoveMotorcycle_requires_ownership()
    {
        var member = NewMember();
        var bike = member.AddMotorcycle("Triumph", "Tiger 900", 2024, "ka01ab1234", Clock.Now).Value;

        Assert.Equal("KA01AB1234", bike.RegistrationNumber);
        Assert.Equal(MemberErrors.MotorcycleNotFound, member.RemoveMotorcycle(Guid.NewGuid()).Error);
        Assert.True(member.RemoveMotorcycle(bike.Id).IsSuccess);
        Assert.Empty(member.Motorcycles);
    }
}
