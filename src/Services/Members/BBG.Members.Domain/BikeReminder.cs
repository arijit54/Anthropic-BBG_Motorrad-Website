using System.Security.Cryptography;
using System.Text;
using BBG.BuildingBlocks.Common.Results;

namespace BBG.Members.Domain;

public enum ReminderKind
{
    ChainLube,
    EngineOil,
    Service,
    Tyres,
    BrakePads,
    AirFilter,
    /// <summary>Anything else, named by the rider.</summary>
    Other,
    Insurance,
    /// <summary>The Pollution Under Control certificate.</summary>
    Puc,
    /// <summary>Another paper with an expiry date, named by the rider.</summary>
    Document
}

public enum ReminderStage { Fine, Soon, Due }

/// <summary>
/// Something the bike needs again and again (every so many km, months, or whichever comes first), or a paper that expires.
/// </summary>
public sealed class BikeReminder
{
    public const int MaxLabelLength = 60;
    public const int SoonDays = 14;
    public const int SoonKm = 300;

    private BikeReminder() { } // EF Core

    internal BikeReminder(Details details)
    {
        Id = Guid.NewGuid();
        Apply(details);
    }

    public Guid Id { get; private set; }
    public ReminderKind Kind { get; private set; }
    public string? Label { get; private set; }
    public int? EveryKm { get; private set; }
    public int? EveryMonths { get; private set; }
    public DateOnly? DoneOn { get; private set; }
    public int? DoneKm { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }

    public bool IsDocument => IsPaper(Kind);
    public DateOnly? DueOn => IsDocument ? ExpiresOn : EveryMonths is { } months ? DoneOn?.AddMonths(months) : null;
    public int? DueKm => DoneKm + EveryKm;

    public static bool IsPaper(ReminderKind kind) => kind is ReminderKind.Insurance or ReminderKind.Puc or ReminderKind.Document;

    public ReminderStage StageAt(int? odometerKm, DateOnly today)
    {
        var (days, km) = (DueOn?.DayNumber - today.DayNumber, DueKm - odometerKm);
        // A paper counts as due the day before it expires, while there is still time to renew it.
        if (days <= (IsDocument ? 1 : 0) || km <= 0) return ReminderStage.Due;
        // A tenth of a short interval: "soon" for a chain lubed every 500 km is the last 50.
        return days <= SoonDays || (km <= SoonKm && km <= EveryKm / 10) ? ReminderStage.Soon : ReminderStage.Fine;
    }

    /// <summary>The same for as long as this due date and stage last, so a rider is told once about each.</summary>
    public Guid NoticeId(ReminderStage stage) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{Id}|{DueOn:yyyy-MM-dd}|{DueKm}|{stage}"))).AsSpan(0, 16));

    internal static Result Check(Details d, DateOnly today)
    {
        if (!Enum.IsDefined(d.Kind)) return BikeLogErrors.InvalidLabel;
        var label = Trim(d.Label);
        if (label is { Length: > MaxLabelLength } || (label is null && d.Kind is (ReminderKind.Other or ReminderKind.Document))) return BikeLogErrors.InvalidLabel;
        if (IsPaper(d.Kind)) return d.ExpiresOn is { Year: >= 1950 and <= 2200 } ? Result.Success() : BikeLogErrors.ExpiryMissing;

        if ((d.EveryKm ?? d.EveryMonths) is null || d.EveryKm is < 50 or > 100_000 || d.EveryMonths is < 1 or > 120) return BikeLogErrors.InvalidInterval;
        if (d.DoneOn is not { } on || (d.EveryKm is not null && d.DoneKm is null)) return BikeLogErrors.LastDoneMissing;
        if (!BikeLog.IsPast(on, today)) return BikeLogErrors.InvalidDate;
        return d.DoneKm is { } km && !BikeLog.IsOdometer(km) ? BikeLogErrors.InvalidOdometer : Result.Success();
    }

    internal void Apply(Details d)
    {
        (Kind, Label) = (d.Kind, Trim(d.Label));
        if (IsPaper(d.Kind)) (EveryKm, EveryMonths, DoneOn, DoneKm, ExpiresOn) = (null, null, null, null, d.ExpiresOn);
        else (EveryKm, EveryMonths, DoneOn, DoneKm, ExpiresOn) = (d.EveryKm, d.EveryMonths, d.DoneOn, d.EveryKm is null ? null : d.DoneKm, null);
    }

    internal Details ToDetails() => new(Kind, Label, EveryKm, EveryMonths, DoneOn, DoneKm, ExpiresOn);

    private static string? Trim(string? label) => string.IsNullOrWhiteSpace(label) ? null : label.Trim();

    public sealed record Details(
        ReminderKind Kind, string? Label, int? EveryKm, int? EveryMonths, DateOnly? DoneOn, int? DoneKm, DateOnly? ExpiresOn);
}
