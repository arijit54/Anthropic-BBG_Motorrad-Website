using BBG.Members.Domain;
using BBG.Testing;

namespace BBG.Members.UnitTests;

public class ShowcaseTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 1, 1);
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
    private static readonly byte[] Webp = [.. "RIFF"u8.ToArray(), 0x24, 0, 0, 0, .. "WEBPVP8 "u8.ToArray()];

    private static Member NewMember() =>
        Member.Create(Guid.NewGuid(), "rider@bbg.example", "Asha Rao", "+91 98450 00000", "Bengaluru", Clock.Now).Value;

    [Fact]
    public void A_profile_is_private_until_the_rider_shows_it()
    {
        var member = NewMember();
        Assert.False(member.IsPublic);
        Assert.Null(member.Handle);
    }

    [Fact]
    public void Going_public_needs_a_handle_and_keeps_it_tidy()
    {
        var member = NewMember();
        Assert.Equal(MemberErrors.HandleRequired, member.UpdateShowcase(true, " ", "Hills every weekend.", 2012, Clock.Now).Error);

        Assert.True(member.UpdateShowcase(true, " @Asha-Rao ", "  Hills every weekend.\r\nChai at every bend.  ", 2012, Clock.Now).IsSuccess);
        Assert.True(member.IsPublic);
        Assert.Equal("asha-rao", member.Handle);
        Assert.Equal("Hills every weekend.\nChai at every bend.", member.Bio);
        Assert.Equal(2012, member.RidingSince);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("asha rao")]
    [InlineData("-asha")]
    [InlineData("asha--rao")]
    [InlineData("asha_rao")]
    [InlineData("captain")]
    [InlineData("bbg")]
    [InlineData("a-very-long-handle-that-keeps-on-going")]
    public void Handles_are_short_plain_and_not_reserved(string handle) =>
        Assert.Equal(MemberErrors.InvalidHandle, NewMember().UpdateShowcase(true, handle, null, null, Clock.Now).Error);

    [Fact]
    public void Going_private_keeps_the_handle_for_later()
    {
        var member = NewMember();
        member.UpdateShowcase(true, "asha-rao", null, null, Clock.Now);
        Assert.True(member.UpdateShowcase(false, member.Handle, null, null, Clock.Now).IsSuccess);
        Assert.False(member.IsPublic);
        Assert.Equal("asha-rao", member.Handle);
    }

    [Fact]
    public void Bio_and_riding_years_are_checked()
    {
        var member = NewMember();
        Assert.Equal(MemberErrors.InvalidBio, member.UpdateShowcase(true, "asha", new string('x', Member.MaxBioLength + 1), null, Clock.Now).Error);
        Assert.Equal(MemberErrors.InvalidRidingSince, member.UpdateShowcase(true, "asha", null, Clock.Now.Year + 1, Clock.Now).Error);
        Assert.Equal(MemberErrors.InvalidRidingSince, member.UpdateShowcase(true, "asha", null, 1900, Clock.Now).Error);
    }

    [Fact]
    public void A_bike_can_be_given_a_nickname_and_story_and_edited()
    {
        var member = NewMember();
        var bike = member.AddMotorcycle("Royal Enfield", "Himalayan 450", 2024, null, Clock.Now, " Black Pearl ", "Took me to Sela Pass.").Value;
        Assert.Equal("Black Pearl", bike.Nickname);

        Assert.True(member.UpdateMotorcycle(bike.Id, "Royal Enfield", "Himalayan 450", 2025, "wb02 ab 1234", null, "Sela and back.", Clock.Now).IsSuccess);
        Assert.Equal(2025, bike.Year);
        Assert.Null(bike.Nickname);
        Assert.Equal("WB02 AB 1234", bike.RegistrationNumber);

        Assert.Equal(MemberErrors.InvalidNickname,
            member.UpdateMotorcycle(bike.Id, "RE", "H", 2024, null, new string('n', Motorcycle.MaxNicknameLength + 1), null, Clock.Now).Error);
        Assert.Equal(MemberErrors.InvalidBikeStory,
            member.UpdateMotorcycle(bike.Id, "RE", "H", 2024, null, null, new string('s', Motorcycle.MaxStoryLength + 1), Clock.Now).Error);
        Assert.Equal(MemberErrors.MotorcycleNotFound, member.UpdateMotorcycle(Guid.NewGuid(), "RE", "H", 2024, null, null, null, Clock.Now).Error);
    }

    [Fact]
    public void A_new_photo_replaces_the_old_one_and_reports_it()
    {
        var member = NewMember();
        var bike = member.AddMotorcycle("KTM", "390 Adventure", 2023, null, Clock.Now).Value;
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        Assert.Null(member.SetMotorcyclePhoto(bike.Id, first, 1920, 1280).Value);
        Assert.Equal(first, member.SetMotorcyclePhoto(bike.Id, second, 1280, 1920).Value);
        Assert.Equal((second, 1280, 1920), (bike.PhotoId!.Value, bike.PhotoWidth, bike.PhotoHeight));

        Assert.Equal(MemberErrors.InvalidImageSize, member.SetMotorcyclePhoto(bike.Id, Guid.NewGuid(), 4000, 3000).Error);
        Assert.Equal(second, member.RemoveMotorcyclePhoto(bike.Id).Value);
        Assert.Null(bike.PhotoId);
        Assert.Equal(0, bike.PhotoWidth);
    }

    [Fact]
    public void Photos_are_checked_by_their_bytes_and_share_one_id()
    {
        var memberId = Guid.NewGuid();
        var photos = MotorcyclePhoto.Create(memberId, new ImageFile(Jpeg, "image/jpeg"), new ImageFile(Webp, "image/webp")).Value;
        Assert.Equal(2, photos.Count);
        Assert.Equal(photos[0].PhotoId, photos[1].PhotoId);
        Assert.All(photos, p => Assert.Equal(memberId, p.MemberId));

        Assert.Equal(MemberErrors.UnsupportedImage, MotorcyclePhoto.Create(memberId, new ImageFile(Jpeg, "image/png"), new ImageFile(Webp, "image/webp")).Error);
        Assert.Equal(MemberErrors.ImageMissing, MotorcyclePhoto.Create(memberId, new ImageFile([], "image/jpeg"), new ImageFile(Webp, "image/webp")).Error);
        Assert.Equal("members.image_too_large",
            MotorcyclePhoto.Create(memberId, new ImageFile([.. Jpeg, .. new byte[MotorcyclePhoto.MaxThumbBytes]], "image/jpeg"), new ImageFile(Webp, "image/webp")).Error.Code);
    }
}
