using BBG.Contracts.Gear;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Application.Channels;
using BBG.Notifications.Application.IntegrationEvents;
using BBG.Notifications.Domain;

namespace BBG.Notifications.UnitTests;

public class GearNotifierTests
{
    private sealed class RecordingDispatcher : INotificationDispatcher
    {
        public List<(IReadOnlyList<Guid> To, NotificationMessage Message)> Sent { get; } = [];

        public Task SendToMembersAsync(IEnumerable<Guid> memberIds, NotificationMessage message, CancellationToken cancellationToken)
        {
            Sent.Add((memberIds.ToList(), message));
            return Task.CompletedTask;
        }

        public Task BroadcastAsync(NotificationMessage message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Gear news goes only to the owner.");
    }

    private static readonly Guid Owner = Guid.NewGuid();

    [Fact]
    public async Task The_owner_hears_who_is_interested_with_their_message_and_never_as_an_SOS_style_push()
    {
        var dispatcher = new RecordingDispatcher();
        await new GearInterestNotifier(dispatcher).HandleAsync(
            new GearInterestShown(Guid.NewGuid(), Owner, "Rynox jacket", "Dev Sen", "Free on Saturday?"), CancellationToken.None);

        var (to, message) = Assert.Single(dispatcher.Sent);
        Assert.Equal([Owner], to);
        Assert.Equal(NotificationCategory.GearInterest, message.Category);
        Assert.Equal("Dev Sen is interested in your Rynox jacket", message.Title);
        Assert.Contains("\"Free on Saturday?\"", message.Body);
        Assert.Null(message.Push);
    }

    [Fact]
    public async Task The_owner_hears_about_approval_and_the_reason_for_a_rejection()
    {
        var dispatcher = new RecordingDispatcher();
        await new GearListingApprovedNotifier(dispatcher).HandleAsync(new GearListingApproved(Guid.NewGuid(), Owner, "Rynox jacket"), CancellationToken.None);
        await new GearListingRejectedNotifier(dispatcher).HandleAsync(new GearListingRejected(Guid.NewGuid(), Owner, "Old helmet", "Helmets over 5 years old can't be listed."), CancellationToken.None);

        Assert.Equal(NotificationCategory.GearListingApproved, dispatcher.Sent[0].Message.Category);
        Assert.Contains("Helmets over 5 years old can't be listed.", dispatcher.Sent[1].Message.Body);
        Assert.All(dispatcher.Sent, s => Assert.Equal([Owner], s.To));
    }
}
