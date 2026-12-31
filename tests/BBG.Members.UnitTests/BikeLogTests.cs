using BBG.Members.Domain;

namespace BBG.Members.UnitTests;

public class BikeLogTests
{
    private static readonly DateOnly Today = new(2027, 1, 10);
    private readonly BikeLog _log = new(Guid.NewGuid(), Guid.NewGuid());

    private static FuelFill.Details Fill(int day, int km, decimal litres, decimal? cost = null, bool full = true, bool missed = false) =>
        new(new DateOnly(2027, 1, day), km, litres, cost, full, missed);

    private static BikeReminder.Details Oil(int doneKm, DateOnly? doneOn = null, int? everyMonths = null) =>
        new(ReminderKind.EngineOil, null, 5000, everyMonths, doneOn ?? new DateOnly(2027, 1, 1), doneKm, null);

    private static BikeReminder.Details Insurance(DateOnly? expires) => new(ReminderKind.Insurance, null, null, null, null, null, expires);

    private void Add(params FuelFill.Details[] fills) { foreach (var f in fills) Assert.True(_log.AddFill(f, Today).IsSuccess); }

    [Fact]
    public void Mileage_is_measured_from_full_tank_to_full_tank_and_counts_part_fills_between()
    {
        Add(Fill(1, 10_000, 12), Fill(3, 10_150, 5, 500, full: false), Fill(5, 10_300, 5, 550));
        var m = Mileage.Of(_log.Fills);

        Assert.Equal((30m, 30m, 30m), (m.AverageKmPerLitre, m.LastKmPerLitre, m.BestKmPerLitre)); // 300 km on 5 + 5 litres; the first 12 don't count
        Assert.Equal(3.5m, m.CostPerKm);
        Assert.Single(m.KmPerLitre);
    }

    [Fact]
    public void One_fill_up_says_nothing_yet_and_a_forgotten_one_breaks_the_chain()
    {
        Add(Fill(1, 10_000, 12));
        Assert.Null(Mileage.Of(_log.Fills).AverageKmPerLitre);

        Add(Fill(3, 10_900, 10, missed: true), Fill(5, 11_300, 10));
        Assert.Equal(40m, Mileage.Of(_log.Fills).AverageKmPerLitre); // not the 90 km/l of the gap
    }

    [Fact]
    public void Cost_per_km_leaves_out_stretches_with_an_unknown_price()
    {
        Add(Fill(1, 1_000, 10), Fill(2, 1_300, 10, 1_050), Fill(3, 1_600, 10));
        Assert.Equal(3.5m, Mileage.Of(_log.Fills).CostPerKm);
    }

    [Fact]
    public void The_odometer_has_to_go_up_with_the_dates()
    {
        Add(Fill(2, 10_000, 10), Fill(6, 10_400, 10));

        Assert.Equal("bikelog.odometer_out_of_order", _log.AddFill(Fill(4, 100_200, 10), Today).Error.Code);
        Assert.Equal("bikelog.odometer_out_of_order", _log.AddFill(Fill(8, 10_400, 10), Today).Error.Code);
        Assert.Equal("bikelog.odometer_out_of_order", _log.AddFill(Fill(8, 105_000, 10), Today).Error.Code); // a digit too many
        Assert.True(_log.AddFill(Fill(4, 10_200, 10), Today).IsSuccess); // one from the past, added later
        Assert.Equal("bikelog.invalid_date", _log.AddFill(Fill(11, 10_800, 10), Today).Error.Code);
    }

    [Fact]
    public void The_latest_reading_is_the_odometer_and_a_mistake_can_be_put_right()
    {
        Add(Fill(2, 10_000, 10), Fill(6, 14_000, 10));
        Assert.Equal(14_000, _log.OdometerKm);

        Assert.True(_log.UpdateFill(_log.Fills.Last().Id, Fill(6, 10_400, 10), Today).IsSuccess);
        Assert.Equal(10_400, _log.OdometerKm);

        _log.SetOdometer(10_550, Today, Today);
        Assert.Equal((10_550, Today), (_log.OdometerKm, _log.OdometerOn));
    }

    [Fact]
    public void A_service_is_due_by_km_or_months_whichever_comes_first()
    {
        _log.AddReminder(Oil(10_000, new DateOnly(2026, 7, 20), everyMonths: 6), Today);
        var oil = _log.Reminders.Single();

        Assert.Equal((15_000, new DateOnly(2027, 1, 20)), (oil.DueKm, oil.DueOn));
        Assert.Equal(ReminderStage.Fine, oil.StageAt(14_000, new DateOnly(2027, 1, 5)));
        Assert.Equal(ReminderStage.Soon, oil.StageAt(14_700, new DateOnly(2027, 1, 5)));
        Assert.Equal(ReminderStage.Soon, oil.StageAt(null, new DateOnly(2027, 1, 6)));
        Assert.Equal(ReminderStage.Due, oil.StageAt(15_000, new DateOnly(2027, 1, 5)));
        Assert.Equal(ReminderStage.Due, oil.StageAt(11_000, new DateOnly(2027, 1, 20)));
    }

    [Fact]
    public void Marking_it_done_starts_the_count_again_and_moves_the_odometer()
    {
        _log.AddReminder(Oil(10_000), Today);
        var oil = _log.Reminders.Single();
        var notice = oil.NoticeId(ReminderStage.Due);
        Assert.Equal(notice, oil.NoticeId(ReminderStage.Due));

        Assert.True(_log.MarkDone(oil.Id, Today, 15_100, Today).IsSuccess);
        Assert.Equal((20_100, 15_100), (oil.DueKm, _log.OdometerKm));
        Assert.NotEqual(notice, oil.NoticeId(ReminderStage.Due)); // the rider hears about the next one too
    }

    [Fact]
    public void Papers_warn_two_weeks_ahead_and_again_the_day_before()
    {
        _log.AddReminder(Insurance(new DateOnly(2027, 2, 1)), Today);
        var paper = _log.Reminders.Single();

        Assert.Equal([ReminderStage.Fine, ReminderStage.Soon, ReminderStage.Soon, ReminderStage.Due, ReminderStage.Due],
            new[] { new DateOnly(2027, 1, 17), new(2027, 1, 18), new(2027, 1, 30), new(2027, 1, 31), new(2027, 3, 1) }.Select(d => paper.StageAt(null, d)));
        Assert.Equal("bikelog.renew_with_date", _log.MarkDone(paper.Id, Today, null, Today).Error.Code);
    }

    [Fact]
    public void A_reminder_needs_what_it_counts_from()
    {
        var today = new DateOnly(2027, 1, 1);
        string Code(BikeReminder.Details d) => _log.AddReminder(d, Today).Error.Code;

        Assert.Equal("bikelog.expiry_missing", Code(Insurance(null)));
        Assert.Equal("bikelog.invalid_interval", Code(new(ReminderKind.ChainLube, null, null, null, today, 100, null)));
        Assert.Equal("bikelog.last_done_missing", Code(new(ReminderKind.ChainLube, null, 500, null, today, null, null)));
        Assert.Equal("bikelog.invalid_label", Code(new(ReminderKind.Other, " ", 500, null, today, 100, null)));
    }
}
