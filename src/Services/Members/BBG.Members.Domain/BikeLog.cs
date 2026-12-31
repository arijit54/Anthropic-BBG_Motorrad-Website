using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

/// <summary>
/// The private logbook of one bike: its fill-ups, odometer and reminders. Only its rider sees it. The id equals the
/// motorcycle's. Kept apart from <see cref="Member"/> so that a profile never loads years of fill-ups.
/// </summary>
public sealed class BikeLog
{
    public const int MaxFills = 2000;
    public const int MaxReminders = 30;
    public const int MaxOdometerKm = 999_999;

    /// <summary>More than anyone rides: beyond this a digit was typed twice.</summary>
    private const int MaxKmPerDay = 2_500;

    private readonly List<FuelFill> _fills = [];
    private readonly List<BikeReminder> _reminders = [];

    private BikeLog() { } // EF Core

    public BikeLog(Guid motorcycleId, Guid memberId) => (Id, MemberId) = (motorcycleId, memberId);

    public Guid Id { get; private set; }
    public Guid MemberId { get; private set; }

    /// <summary>The odometer as the rider typed it in, apart from a fill-up.</summary>
    public int? ReadingKm { get; private set; }
    public DateOnly? ReadingOn { get; private set; }

    /// <summary>The latest reading of all: from a fill-up or typed in.</summary>
    public int? OdometerKm { get; private set; }
    public DateOnly? OdometerOn { get; private set; }

    public IReadOnlyCollection<FuelFill> Fills => _fills.AsReadOnly();
    public IReadOnlyCollection<BikeReminder> Reminders => _reminders.AsReadOnly();

    public Result SetOdometer(int km, DateOnly on, DateOnly today)
    {
        if (!IsOdometer(km)) return BikeLogErrors.InvalidOdometer;
        if (!IsPast(on, today)) return BikeLogErrors.InvalidDate;
        (ReadingKm, ReadingOn) = (km, on);
        FindOdometer();
        return Result.Success();
    }

    public Result AddFill(FuelFill.Details details, DateOnly today)
    {
        if (_fills.Count >= MaxFills) return BikeLogErrors.TooManyFills;
        var check = Check(details, null, today);
        if (check.IsFailure) return check;
        _fills.Add(new FuelFill(details));
        FindOdometer();
        return Result.Success();
    }

    public Result UpdateFill(Guid fillId, FuelFill.Details details, DateOnly today)
    {
        if (_fills.Find(f => f.Id == fillId) is not { } fill) return BikeLogErrors.FillNotFound;
        var check = Check(details, fillId, today);
        if (check.IsFailure) return check;
        fill.Apply(details);
        FindOdometer();
        return Result.Success();
    }

    public Result RemoveFill(Guid fillId)
    {
        if (_fills.RemoveAll(f => f.Id == fillId) == 0) return BikeLogErrors.FillNotFound;
        FindOdometer();
        return Result.Success();
    }

    public Result AddReminder(BikeReminder.Details details, DateOnly today)
    {
        if (_reminders.Count >= MaxReminders) return BikeLogErrors.TooManyReminders;
        var check = BikeReminder.Check(details, today);
        if (check.IsFailure) return check;
        _reminders.Add(new BikeReminder(details));
        return Result.Success();
    }

    public Result UpdateReminder(Guid reminderId, BikeReminder.Details details, DateOnly today)
    {
        if (_reminders.Find(r => r.Id == reminderId) is not { } reminder) return BikeLogErrors.ReminderNotFound;
        var check = BikeReminder.Check(details, today);
        if (check.IsFailure) return check;
        reminder.Apply(details);
        return Result.Success();
    }

    public Result RemoveReminder(Guid reminderId) =>
        _reminders.RemoveAll(r => r.Id == reminderId) == 0 ? BikeLogErrors.ReminderNotFound : Result.Success();

    /// <summary>The work was done, so the count starts again; a reading later than the ones known becomes the odometer.</summary>
    public Result MarkDone(Guid reminderId, DateOnly on, int? km, DateOnly today)
    {
        if (_reminders.Find(r => r.Id == reminderId) is not { } reminder) return BikeLogErrors.ReminderNotFound;
        var details = reminder.ToDetails() with { DoneOn = on, DoneKm = km ?? (reminder.EveryKm is null ? null : OdometerKm) };
        if (reminder.IsDocument) return BikeLogErrors.RenewWithDate;
        var check = BikeReminder.Check(details, today);
        if (check.IsFailure) return check;
        reminder.Apply(details);
        if (km is { } read && (OdometerOn is null || on >= OdometerOn && read > OdometerKm))
        {
            (ReadingKm, ReadingOn) = (read, on);
            FindOdometer();
        }
        return Result.Success();
    }

    private Result Check(FuelFill.Details f, Guid? except, DateOnly today)
    {
        if (!IsOdometer(f.OdometerKm)) return BikeLogErrors.InvalidOdometer;
        if (!IsPast(f.On, today)) return BikeLogErrors.InvalidDate;
        if (f.Litres is < 0.1m or > 100m) return BikeLogErrors.InvalidLitres;
        if (f.Cost is < 0m or > 100_000m) return BikeLogErrors.InvalidCost;

        // One wrong digit would spoil the mileage on both sides of it, so the odometer has to go up with the dates.
        var clash = _fills.Where(o => o.Id != except).OrderBy(o => Math.Abs(o.On.DayNumber - f.On.DayNumber)).FirstOrDefault(o => o.OdometerKm == f.OdometerKm
            || (o.On < f.On && o.OdometerKm > f.OdometerKm) || (o.On > f.On && o.OdometerKm < f.OdometerKm)
            || Math.Abs(o.OdometerKm - f.OdometerKm) > MaxKmPerDay * (Math.Abs(o.On.DayNumber - f.On.DayNumber) + 1));
        return clash is null ? Result.Success() : BikeLogErrors.OdometerOutOfOrder(clash);
    }

    private void FindOdometer()
    {
        var latest = _fills.Select(f => (f.On, Km: f.OdometerKm))
            .Concat(ReadingOn is { } on && ReadingKm is { } km ? [(on, km)] : [])
            .OrderByDescending(r => r.On).ThenByDescending(r => r.Km).Select(r => ((DateOnly On, int Km)?)r).FirstOrDefault();
        (OdometerOn, OdometerKm) = (latest?.On, latest?.Km);
    }

    internal static bool IsOdometer(int km) => km is >= 0 and <= MaxOdometerKm;
    internal static bool IsPast(DateOnly on, DateOnly today) => on.Year >= 1950 && on <= today;
}

/// <summary>One visit to the pump.</summary>
public sealed class FuelFill
{
    private FuelFill() { } // EF Core

    internal FuelFill(Details details)
    {
        Id = Guid.NewGuid();
        Apply(details);
    }

    public Guid Id { get; private set; }
    public DateOnly On { get; private set; }
    public int OdometerKm { get; private set; }
    public decimal Litres { get; private set; }

    /// <summary>What was paid in all, in rupees; null when the rider didn't note it.</summary>
    public decimal? Cost { get; private set; }

    /// <summary>Filled to the top. Mileage is only known from one full tank to the next.</summary>
    public bool FullTank { get; private set; }

    /// <summary>The rider forgot to log the fill-up before this one, so the distance since the last one says nothing.</summary>
    public bool MissedBefore { get; private set; }

    internal void Apply(Details d) =>
        (On, OdometerKm, Litres, Cost, FullTank, MissedBefore) = (d.On, d.OdometerKm, d.Litres, d.Cost, d.FullTank, d.MissedBefore);

    public sealed record Details(DateOnly On, int OdometerKm, decimal Litres, decimal? Cost, bool FullTank, bool MissedBefore);
}

public static class BikeLogErrors
{
    public static readonly Error InvalidOdometer = Error.Validation("bikelog.invalid_odometer", $"The odometer must be a whole number of km, up to {BikeLog.MaxOdometerKm:N0}.");
    public static readonly Error InvalidDate = Error.Validation("bikelog.invalid_date", "Choose today or an earlier date.");
    public static readonly Error InvalidLitres = Error.Validation("bikelog.invalid_litres", "Litres must be between 0.1 and 100.");
    public static readonly Error InvalidCost = Error.Validation("bikelog.invalid_cost", "The amount paid must be between ₹0 and ₹1,00,000.");
    public static readonly Error TooManyFills = Error.Validation("bikelog.too_many_fills", $"A bike's log holds {BikeLog.MaxFills} fill-ups. Remove some old ones first.");
    public static readonly Error TooManyReminders = Error.Validation("bikelog.too_many_reminders", $"A bike can have {BikeLog.MaxReminders} reminders.");
    public static readonly Error FillNotFound = Error.NotFound("bikelog.fill_not_found", "That fill-up is no longer in the log.");
    public static readonly Error ReminderNotFound = Error.NotFound("bikelog.reminder_not_found", "That reminder no longer exists.");
    public static readonly Error InvalidLabel = Error.Validation("bikelog.invalid_label", $"Give the reminder a name of up to {BikeReminder.MaxLabelLength} characters.");
    public static readonly Error InvalidInterval = Error.Validation("bikelog.invalid_interval", "Choose how often: every 50 to 100,000 km, every 1 to 120 months, or both.");
    public static readonly Error LastDoneMissing = Error.Validation("bikelog.last_done_missing", "Fill in when it was last done: the date, and the odometer if it counts km.");
    public static readonly Error ExpiryMissing = Error.Validation("bikelog.expiry_missing", "Fill in the date it expires.");
    public static readonly Error RenewWithDate = Error.Validation("bikelog.renew_with_date", "Renewed? Edit the reminder and fill in the new expiry date.");

    public static Error OdometerOutOfOrder(FuelFill other) => Error.Validation("bikelog.odometer_out_of_order",
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"That doesn't fit your log: the odometer read {other.OdometerKm:N0} km on {other.On:d MMM yyyy}. Check the date and the odometer."));
}
