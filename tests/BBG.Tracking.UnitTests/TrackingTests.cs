using BBG.BuildingBlocks.Common.Results;
using BBG.Contracts.Tracking;
using BBG.Testing;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Application.UseCases;
using BBG.Tracking.Domain;

namespace BBG.Tracking.UnitTests;

public class TrackingTests
{
    private static readonly Guid RideId = Guid.NewGuid();
    private static readonly Caller Leader = new(Guid.NewGuid(), "Leader", false);
    private static readonly Caller Asha = new(Guid.NewGuid(), "Asha", false);
    private static readonly Caller Vikram = new(Guid.NewGuid(), "Vikram", false);
    private static readonly Caller Stranger = new(Guid.NewGuid(), "Stranger", false);

    private readonly FixedClock _clock = FixedClock.At(2027, 1, 22);
    private readonly FakeRosters _rosters = new();
    private readonly InMemorySessions _sessions = new();
    private readonly InMemoryPositions _positions = new();
    private readonly InMemoryAlerts _alerts = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly CountingUnitOfWork _uow = new();
    private readonly RecordingFeed _feed = new();

    public TrackingTests() =>
        _rosters.Rosters[RideId] = new RideRoster(RideId, "West Sikkim", _clock.Now.AddHours(1), true, Leader.Id, new HashSet<Guid> { Asha.Id, Vikram.Id });

    private StartLiveSessionHandler Start() => new(_rosters, _sessions, _uow, _feed, _clock);
    private EndLiveSessionHandler End() => new(_rosters, _sessions, _positions, _uow, _feed, _clock);
    private ReportPositionsHandler Report() => new(_rosters, _sessions, _positions, _outbox, _uow, _feed, _clock);
    private RaiseSosHandler Raise() => new(_rosters, _alerts, _outbox, _uow, _feed, _clock);
    private AcknowledgeSosHandler Ack() => new(_rosters, _alerts, _outbox, _uow, _feed, _clock);
    private ResolveSosHandler Resolve() => new(_rosters, _alerts, _outbox, _uow, _feed, _clock);

    private PositionReport At(double lat, TimeSpan ago) => new(lat, 88.6, 40, 90, 8, _clock.Now - ago);

    private async Task GoLive() => Assert.True((await Start().HandleAsync(new StartLiveSessionCommand(RideId, Leader), default)).IsSuccess);

    [Fact]
    public async Task Only_the_leader_or_an_admin_can_start_tracking()
    {
        var byRider = await Start().HandleAsync(new StartLiveSessionCommand(RideId, Asha), default);
        Assert.Equal(TrackingErrors.NotLeader, byRider.Error);

        var byAdmin = await Start().HandleAsync(new StartLiveSessionCommand(RideId, new Caller(Guid.NewGuid(), "Admin", true)), default);
        Assert.Equal("Live", byAdmin.Value.Status);
    }

    [Fact]
    public async Task Positions_are_refused_before_the_session_is_live()
    {
        var result = await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha, [At(27.3, TimeSpan.Zero)]), default);
        Assert.Equal(TrackingErrors.SessionNotLive, result.Error);
    }

    [Fact]
    public async Task Riders_not_on_the_ride_cannot_share_or_see_positions()
    {
        await GoLive();
        var report = await Report().HandleAsync(new ReportPositionsCommand(RideId, Stranger, [At(27.3, TimeSpan.Zero)]), default);
        var view = await new GetLiveRideHandler(_rosters, _sessions, _positions, _alerts).HandleAsync(new GetLiveRideQuery(RideId, Stranger), default);

        Assert.Equal(TrackingErrors.NotOnRide, report.Error);
        Assert.Equal(TrackingErrors.NotOnRide, view.Error);
    }

    [Fact]
    public async Task An_offline_batch_moves_the_rider_to_the_newest_fix_and_late_fixes_never_move_them_back()
    {
        await GoLive();
        var batch = await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha,
            [At(27.10, TimeSpan.FromMinutes(9)), At(27.30, TimeSpan.FromMinutes(1)), At(27.20, TimeSpan.FromMinutes(5))]), default);
        Assert.True(batch.Value.Moved);
        Assert.Equal(27.30, _positions.Items.Single().Latitude);

        var late = await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha, [At(27.25, TimeSpan.FromMinutes(3))]), default);
        Assert.False(late.Value.Moved);
        Assert.Equal(27.30, _positions.Items.Single().Latitude);
    }

    [Fact]
    public async Task Fixes_that_are_too_old_or_from_the_future_are_ignored_and_bad_coordinates_rejected()
    {
        await GoLive();
        var stale = await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha,
            [At(27.3, TimeSpan.FromHours(7)), At(27.3, TimeSpan.FromMinutes(-10))]), default);
        Assert.False(stale.Value.Moved);
        Assert.Empty(_positions.Items);

        var invalid = await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha, [new PositionReport(95, 88, null, null, null, _clock.Now)]), default);
        Assert.Equal(TrackingErrors.InvalidPosition, invalid.Error);
    }

    [Fact]
    public async Task Ending_the_session_deletes_every_position_and_it_can_go_live_again_next_morning()
    {
        await GoLive();
        await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha, [At(27.3, TimeSpan.Zero)]), default);

        var ended = await End().HandleAsync(new EndLiveSessionCommand(RideId, Leader), default);
        Assert.Equal("Ended", ended.Value.Status);
        Assert.Empty(_positions.Items);

        _clock.Now = _clock.Now.AddHours(12);
        await GoLive();
        Assert.True(_sessions.Items[RideId].IsLive);
    }

    [Fact]
    public async Task Sos_works_without_a_live_session_and_alerts_everyone_but_the_rider()
    {
        var result = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.33, 88.36, "  Fell near the hairpin  "), default);

        Assert.Equal("Open", result.Value.Status);
        Assert.Equal("Fell near the hairpin", result.Value.Message);
        var raised = _outbox.Single<SosRaised>();
        Assert.Equal(new[] { Leader.Id, Vikram.Id }.Order(), raised.RecipientIds.Order());
        Assert.Contains(_feed.Pushed, p => p is SosAlertDto);
    }

    [Fact]
    public async Task Pressing_sos_again_updates_the_open_alert_without_a_second_broadcast()
    {
        var first = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.33, 88.36, null), default);
        var second = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.34, 88.37, "Bike won't start"), default);

        Assert.Equal(first.Value.Id, second.Value.Id);
        Assert.Equal(27.34, second.Value.Latitude);
        Assert.Single(_outbox.Events);
    }

    [Fact]
    public async Task Another_rider_acknowledges_then_the_rider_marks_themselves_safe()
    {
        var alert = (await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, null, null, null), default)).Value;

        Assert.Equal(TrackingErrors.CannotAcknowledgeOwnAlert, (await Ack().HandleAsync(new AcknowledgeSosCommand(alert.Id, Asha), default)).Error);
        var acked = await Ack().HandleAsync(new AcknowledgeSosCommand(alert.Id, Vikram), default);
        Assert.Equal("Acknowledged", acked.Value.Status);
        Assert.Equal("Vikram", acked.Value.AcknowledgedByName);

        // Everyone's phone stops ringing, once: a second responder changes nothing.
        await Ack().HandleAsync(new AcknowledgeSosCommand(alert.Id, Leader), default);
        var responding = _outbox.Single<SosAcknowledged>();
        Assert.Equal("Vikram", responding.AcknowledgedByName);
        Assert.Equal(new[] { Leader.Id, Vikram.Id }.Order(), responding.RecipientIds.Order());

        var safe = await Resolve().HandleAsync(new ResolveSosCommand(alert.Id, Asha), default);
        Assert.Equal("Resolved", safe.Value.Status);
        Assert.True(_outbox.Single<SosResolved>().ResolvedByRider);

        await Resolve().HandleAsync(new ResolveSosCommand(alert.Id, Leader), default);
        Assert.Single(_outbox.Events.OfType<SosResolved>());
    }

    [Fact]
    public async Task Only_the_rider_or_the_leader_can_close_an_sos_and_strangers_cannot_see_it()
    {
        var alert = (await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, null, null, null), default)).Value;

        Assert.Equal(TrackingErrors.NotAllowedToResolve, (await Resolve().HandleAsync(new ResolveSosCommand(alert.Id, Vikram), default)).Error);
        Assert.Equal(TrackingErrors.AlertNotFound, (await Ack().HandleAsync(new AcknowledgeSosCommand(alert.Id, Stranger), default)).Error);
        Assert.Equal("Resolved", (await Resolve().HandleAsync(new ResolveSosCommand(alert.Id, Leader), default)).Value.Status);
    }

    [Fact]
    public async Task Sos_validates_its_input_and_reports_an_unavailable_roster()
    {
        var tooLong = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, null, null, new string('x', 281)), default);
        Assert.Equal(TrackingErrors.MessageTooLong, tooLong.Error);

        _rosters.Down = true;
        var down = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, null, null, null), default);
        Assert.Equal(ErrorType.Unavailable, down.Error.Type);
    }

    [Fact]
    public async Task An_sos_sent_again_after_a_lost_reply_stays_one_alert()
    {
        var id = Guid.NewGuid();
        var command = new RaiseSosCommand(RideId, Asha, 27.3, 88.6, "Crash", id, _clock.Now);
        var first = await Raise().HandleAsync(command, default);
        var second = await Raise().HandleAsync(command, default);

        Assert.Equal(id, first.Value.Id);
        Assert.Equal(id, second.Value.Id);
        Assert.Single(_alerts.Items);
        _outbox.Single<SosRaised>();
    }

    [Fact]
    public async Task Pressing_sos_on_an_old_alert_nobody_closed_alerts_everyone_again()
    {
        var first = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.3, 88.6, "Breakdown"), default);
        await Ack().HandleAsync(new AcknowledgeSosCommand(first.Value.Id, Vikram), default);
        _clock.Now = _clock.Now.AddMinutes(11);

        var again = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.4, 88.7, "Crash"), default);

        Assert.Equal((first.Value.Id, "Open", (string?)null, _clock.Now), (again.Value.Id, again.Value.Status, again.Value.AcknowledgedByName, again.Value.RaisedAt));
        Assert.Equal(2, _outbox.Events.OfType<SosRaised>().Count());
    }

    private Task<Result<int>> LookForSilence() =>
        new FindOverdueRidersHandler(_rosters, _positions, _outbox, _uow, _clock).HandleAsync(new FindOverdueRidersCommand(TimeSpan.FromMinutes(30)), default);

    private Task Share(Caller who, double lat = 27.3) => Report().HandleAsync(new ReportPositionsCommand(RideId, who, [At(lat, TimeSpan.Zero)]), default);

    [Fact]
    public async Task The_leader_is_told_once_about_silent_riders_and_again_when_they_are_back()
    {
        await GoLive();
        await Share(Leader); await Share(Asha); await Share(Vikram);
        _clock.Now = _clock.Now.AddMinutes(20);
        await Share(Leader); await Share(Vikram);
        _clock.Now = _clock.Now.AddMinutes(11);

        Assert.Equal(1, (await LookForSilence()).Value);
        Assert.Equal(0, (await LookForSilence()).Value);
        var overdue = _outbox.Single<RidersOverdue>();
        Assert.Equal((Asha.Id, 31), (Assert.Single(overdue.Riders).MemberId, (int)(overdue.At - overdue.Riders[0].LastHeardAt).TotalMinutes));
        Assert.Equal([Leader.Id], overdue.RecipientIds);

        await Share(Asha);
        await Share(Asha);
        Assert.Equal((Asha.Id, "Asha"), (_outbox.Single<RiderBackInContact>().MemberId, _outbox.Single<RiderBackInContact>().MemberName));
    }

    [Fact]
    public async Task When_the_leader_is_silent_the_riders_still_in_contact_are_told()
    {
        await GoLive();
        await Share(Leader);
        _clock.Now = _clock.Now.AddMinutes(35);
        await Share(Asha);
        await LookForSilence();

        Assert.Equal(new[] { Asha.Id, Vikram.Id }.Order(), _outbox.Single<RidersOverdue>().RecipientIds.Order());
    }

    [Fact]
    public async Task Standing_still_or_stopping_on_purpose_is_not_silence()
    {
        await GoLive();
        var parked = At(27.3, TimeSpan.Zero);
        await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha, [parked]), default);
        await Share(Vikram);
        Assert.True((await new StopSharingHandler(_rosters, _positions, _uow, _feed, _clock).HandleAsync(new StopSharingCommand(RideId, Vikram), default)).IsSuccess);
        Assert.True(_feed.Pushed.OfType<RiderPositionDto>().Last().SharingStopped);

        _clock.Now = _clock.Now.AddMinutes(25);
        await Report().HandleAsync(new ReportPositionsCommand(RideId, Asha, [parked]), default); // same place, still there
        _clock.Now = _clock.Now.AddMinutes(25);

        Assert.Equal(0, (await LookForSilence()).Value);
        await Share(Vikram);
        Assert.False(_feed.Pushed.OfType<RiderPositionDto>().Last().SharingStopped);
    }

    [Fact]
    public async Task Without_the_roster_silence_is_reported_in_a_later_round()
    {
        await GoLive();
        await Share(Asha);
        _clock.Now = _clock.Now.AddMinutes(40);
        _rosters.Down = true;
        Assert.Equal(0, (await LookForSilence()).Value);
        _rosters.Down = false;
        Assert.Equal(1, (await LookForSilence()).Value);
    }

    [Fact]
    public async Task An_sos_that_was_closed_is_not_raised_again_by_a_late_retry()
    {
        var command = new RaiseSosCommand(RideId, Asha, 27.3, 88.6, "Crash", Guid.NewGuid(), _clock.Now);
        await Raise().HandleAsync(command, default);
        await Resolve().HandleAsync(new ResolveSosCommand(command.AlertId!.Value, Asha), default);

        var late = await Raise().HandleAsync(command, default);

        Assert.Equal("Resolved", late.Value.Status);
        Assert.Single(_alerts.Items);
        _outbox.Single<SosRaised>();
    }

    [Fact]
    public async Task Someone_elses_alert_id_does_not_stop_an_sos()
    {
        var id = Guid.NewGuid();
        await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.3, 88.6, null, id), default);
        var other = await Raise().HandleAsync(new RaiseSosCommand(RideId, Vikram, 27.4, 88.7, null, id), default);

        Assert.True(other.IsSuccess);
        Assert.NotEqual(id, other.Value.Id);
        Assert.Equal(2, _alerts.Items.Count);
    }

    [Fact]
    public async Task An_sos_that_waited_for_signal_says_when_it_was_pressed()
    {
        var pressed = _clock.Now.AddMinutes(-35);
        var late = await Raise().HandleAsync(new RaiseSosCommand(RideId, Asha, 27.3, 88.6, null, Guid.NewGuid(), pressed), default);
        var prompt = await Raise().HandleAsync(new RaiseSosCommand(RideId, Vikram, 27.3, 88.6, null, Guid.NewGuid(), _clock.Now.AddSeconds(-3)), default);

        Assert.Equal((pressed, _clock.Now), (late.Value.PressedAt!.Value, late.Value.RaisedAt)); // raised now, so phones ring now
        Assert.Null(prompt.Value.PressedAt);
    }
}

public class PositionFixTimeTests
{
    [Fact]
    public void A_fix_with_a_local_offset_is_kept_as_the_same_moment_in_UTC()
    {
        var ist = new DateTimeOffset(2026, 3, 8, 6, 0, 0, TimeSpan.FromHours(5.5));

        var fix = BBG.Tracking.Domain.PositionFix.Create(22.57, 88.36, 40, 90, 8, ist).Value;

        Assert.Equal(TimeSpan.Zero, fix.RecordedAt.Offset);
        Assert.Equal(ist, fix.RecordedAt);
    }
}
