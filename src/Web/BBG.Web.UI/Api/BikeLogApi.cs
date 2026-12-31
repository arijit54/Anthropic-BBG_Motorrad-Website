using System.Globalization;
using System.Net.Http.Json;

namespace BBG.Web.UI.Api;

public sealed record FuelFill(
    Guid Id, DateOnly On, int OdometerKm, decimal Litres, decimal? Cost, bool FullTank, bool MissedBefore, decimal? KmPerLitre);

public sealed record BikeReminder(
    Guid Id, string Kind, string? Label, int? EveryKm, int? EveryMonths, DateOnly? DoneOn, int? DoneKm, DateOnly? ExpiresOn,
    DateOnly? DueOn, int? DueKm, string Stage);

public sealed record MonthSpend(DateOnly Month, decimal Cost, decimal Litres);

public sealed record BikeLog(
    Guid MotorcycleId, int? OdometerKm, DateOnly? OdometerOn, decimal? AverageKmPerLitre, decimal? LastKmPerLitre, decimal? BestKmPerLitre,
    decimal? CostPerKm, List<MonthSpend> Months, List<FuelFill> Fills, List<BikeReminder> Reminders)
{
    public static BikeLog Empty(Guid bike) => new(bike, null, null, null, null, null, null, [], [], []);
}

/// <summary>A fill-up as typed in. Fields are empty until the rider fills them.</summary>
public sealed class FillForm
{
    public DateOnly? On { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int? OdometerKm { get; set; }
    public decimal? Litres { get; set; }
    public decimal? Cost { get; set; }
    public bool FullTank { get; set; } = true;
    public bool MissedBefore { get; set; }

    public static FillForm From(FuelFill f) => new()
    {
        On = f.On, OdometerKm = f.OdometerKm, Litres = f.Litres, Cost = f.Cost, FullTank = f.FullTank, MissedBefore = f.MissedBefore
    };

    public string? Missing() => On is null || OdometerKm is null || Litres is null ? "Fill in the date, the odometer and the litres." : null;
}

public sealed class ReminderForm
{
    public string Kind { get; set; } = "ChainLube";
    public string? Label { get; set; }
    public int? EveryKm { get; set; }
    public int? EveryMonths { get; set; }
    public DateOnly? DoneOn { get; set; }
    public int? DoneKm { get; set; }
    public DateOnly? ExpiresOn { get; set; }

    public bool IsPaper => BikeText.IsPaper(Kind);
    public bool NeedsName => Kind is "Other" or "Document";

    /// <summary>A new reminder with usual intervals; the bike's own manual knows better, so the rider can change them.</summary>
    public static ReminderForm New(string kind, int? odometerKm)
    {
        var form = new ReminderForm { DoneOn = DateOnly.FromDateTime(DateTime.Today), DoneKm = odometerKm };
        form.Choose(kind);
        return form;
    }

    public void Choose(string kind)
    {
        Kind = kind;
        (EveryKm, EveryMonths) = kind switch
        {
            "ChainLube" => (500, null),
            "EngineOil" => (5000, 6),
            "Service" => (5000, 6),
            "Tyres" => (5000, null),
            "BrakePads" => (5000, null),
            "AirFilter" => (10000, 12),
            _ => ((int?)null, (int?)null)
        };
    }

    public static ReminderForm From(BikeReminder r) => new()
    {
        Kind = r.Kind, Label = r.Label, EveryKm = r.EveryKm, EveryMonths = r.EveryMonths, DoneOn = r.DoneOn, DoneKm = r.DoneKm, ExpiresOn = r.ExpiresOn
    };
}

public interface IBikeLogApi
{
    Task<ApiResult<List<BikeLog>>> ListMineAsync(CancellationToken ct = default);
    Task<ApiResult<BikeLog>> SetOdometerAsync(Guid bike, int km, DateOnly on, CancellationToken ct = default);
    /// <param name="id">Null adds a new one.</param>
    Task<ApiResult<BikeLog>> SaveFillAsync(Guid bike, Guid? id, FillForm form, CancellationToken ct = default);
    Task<ApiResult<BikeLog>> RemoveFillAsync(Guid bike, Guid id, CancellationToken ct = default);
    /// <param name="id">Null adds a new one.</param>
    Task<ApiResult<BikeLog>> SaveReminderAsync(Guid bike, Guid? id, ReminderForm form, CancellationToken ct = default);
    Task<ApiResult<BikeLog>> RemoveReminderAsync(Guid bike, Guid id, CancellationToken ct = default);
    Task<ApiResult<BikeLog>> MarkDoneAsync(Guid bike, Guid id, DateOnly on, int? km, CancellationToken ct = default);
}

internal sealed class BikeLogApi(HttpClient http) : IBikeLogApi
{
    private const string Root = "api/members/me/bike-logs";

    public async Task<ApiResult<List<BikeLog>>> ListMineAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<BikeLog>>(await http.GetAsync(Root, ct), ct);

    public Task<ApiResult<BikeLog>> SetOdometerAsync(Guid bike, int km, DateOnly on, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"{bike}/odometer", new { km, on }, ct);

    public Task<ApiResult<BikeLog>> SaveFillAsync(Guid bike, Guid? id, FillForm form, CancellationToken ct = default) =>
        id is null ? SendAsync(HttpMethod.Post, $"{bike}/fills", form, ct) : SendAsync(HttpMethod.Put, $"{bike}/fills/{id}", form, ct);

    public Task<ApiResult<BikeLog>> RemoveFillAsync(Guid bike, Guid id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"{bike}/fills/{id}", null, ct);

    public Task<ApiResult<BikeLog>> SaveReminderAsync(Guid bike, Guid? id, ReminderForm form, CancellationToken ct = default)
    {
        var body = new { form.Kind, form.Label, form.EveryKm, form.EveryMonths, form.DoneOn, form.DoneKm, form.ExpiresOn };
        return id is null ? SendAsync(HttpMethod.Post, $"{bike}/reminders", body, ct) : SendAsync(HttpMethod.Put, $"{bike}/reminders/{id}", body, ct);
    }

    public Task<ApiResult<BikeLog>> RemoveReminderAsync(Guid bike, Guid id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"{bike}/reminders/{id}", null, ct);

    public Task<ApiResult<BikeLog>> MarkDoneAsync(Guid bike, Guid id, DateOnly on, int? km, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, $"{bike}/reminders/{id}/done", new { on, km }, ct);

    private async Task<ApiResult<BikeLog>> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"{Root}/{path}") { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        try
        {
            return await ApiResponseReader.ReadAsync<BikeLog>(await http.SendAsync(request, ct), ct);
        }
        catch (HttpRequestException)
        {
            // Pumps are often where the signal isn't: what was typed stays in the form.
            return new(null, "No connection. Nothing was saved yet: try again when you have signal.", System.Net.HttpStatusCode.ServiceUnavailable);
        }
    }
}

public static class BikeText
{
    public static readonly (string Key, string Name)[] Kinds =
    [
        ("ChainLube", "Chain lube"), ("EngineOil", "Engine oil"), ("Service", "Service"), ("Tyres", "Tyre check"), ("BrakePads", "Brake pads"),
        ("AirFilter", "Air filter"), ("Insurance", "Insurance"), ("Puc", "PUC certificate"), ("Other", "Other work"), ("Document", "Other document")
    ];

    public static bool IsPaper(string kind) => kind is "Insurance" or "Puc" or "Document";
    public static string Name(BikeReminder r) => r.Label ?? Kinds.FirstOrDefault(k => k.Key == r.Kind).Name ?? "Reminder";
    public static string Km(int km) => $"{Group(km)} km";
    public static string Rupees(decimal amount) => $"₹{Group(decimal.Round(amount))}";
    public static string Date(DateOnly d) => d.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    public static string Number(decimal n) => n.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The Indian way, 1,25,000, also where the browser has no Indian culture data.</summary>
    private static string Group(decimal n)
    {
        var digits = decimal.Truncate(Math.Abs(n)).ToString("0", CultureInfo.InvariantCulture);
        for (var at = digits.Length - 3; at > 0; at -= 2) digits = digits.Insert(at, ",");
        return (n < 0 ? "-" : "") + digits;
    }

    /// <summary>When it is due, as in "in 230 km or by 4 Mar 2027".</summary>
    public static string When(BikeReminder r, int? odometerKm, DateOnly today)
    {
        var days = r.DueOn?.DayNumber - today.DayNumber;
        if (IsPaper(r.Kind))
        {
            return days switch { < 0 => $"Expired on {Date(r.DueOn!.Value)}", 0 => "Expires today", 1 => "Expires tomorrow", <= 60 => $"Expires in {days} days, on {Date(r.DueOn!.Value)}", _ => $"Valid until {Date(r.DueOn!.Value)}" };
        }

        var parts = new List<string>();
        if (r.DueKm is { } due)
            parts.Add((due - odometerKm) switch { null => $"at {Km(due)}", 0 => "due now", < 0 and var over => $"{Km(-over)} over", { } left => $"in {Km(left)}" });
        if (r.DueOn is { } on) parts.Add(days < 0 ? $"since {Date(on)}" : days == 0 ? "today" : $"by {Date(on)}");
        var text = string.Join(" or ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    public static string Every(BikeReminder r) => IsPaper(r.Kind) ? "" : "Every " + string.Join(" or ",
        new[] { r.EveryKm is { } km ? Km(km) : null, r.EveryMonths is { } m ? m == 1 ? "month" : $"{m} months" : null }.OfType<string>());
}
