using BBG.Registrations.Domain;
using BBG.Testing;

namespace BBG.Registrations.UnitTests;

public class RideRegistrationTests
{
    private static readonly FixedClock Clock = FixedClock.At(2026, 3, 1);

    private static RideRegistration Pending() =>
        RideRegistration.Submit(Guid.NewGuid(), Guid.NewGuid(), "Coastal run", Clock.Now.AddDays(3), Clock.Now);

    [Fact]
    public void New_registration_is_pending_and_active()
    {
        var r = Pending();
        Assert.Equal(RegistrationStatus.Pending, r.Status);
        Assert.True(r.IsActive);
    }

    [Fact]
    public void Confirm_and_reject_are_idempotent()
    {
        var confirmed = Pending();
        Assert.True(confirmed.Confirm(Clock.Now).IsSuccess);
        Assert.True(confirmed.Confirm(Clock.Now).IsSuccess);

        var rejected = Pending();
        Assert.True(rejected.Reject("Full", Clock.Now).IsSuccess);
        Assert.True(rejected.Reject("Full", Clock.Now).IsSuccess);
    }

    [Fact]
    public void A_cancelled_registration_cannot_be_confirmed_later()
    {
        var r = Pending();
        r.Cancel("Changed plans", Clock.Now);
        Assert.Equal(RegistrationErrors.InvalidTransition, r.Confirm(Clock.Now).Error);
        Assert.Equal(RegistrationStatus.Cancelled, r.Status);
    }

    [Fact]
    public void A_rejected_registration_cannot_be_cancelled()
    {
        var r = Pending();
        r.Reject("Full", Clock.Now);
        Assert.Equal(RegistrationErrors.NotCancellable, r.Cancel("x", Clock.Now).Error);
    }

    [Fact]
    public void RefreshRide_follows_the_captain_s_changes()
    {
        var r = Pending();
        var newStart = new DateTimeOffset(2026, 3, 9, 6, 0, 0, TimeSpan.FromHours(5.5));

        r.RefreshRide("Coastal run, via Kolaghat", newStart);

        Assert.Equal("Coastal run, via Kolaghat", r.RideTitle);
        Assert.Equal(newStart, r.RideStartsAt);
        Assert.Equal(TimeSpan.Zero, r.RideStartsAt.Offset);
    }
}
