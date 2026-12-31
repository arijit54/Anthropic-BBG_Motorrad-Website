using System.Globalization;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.Channels;

/// <summary>Tells riders that their bike needs something or a paper is about to expire, once for each stage of each reminder.</summary>
public sealed class BikeReminderNotifier(IBikeReminderSource reminders, INotificationRepository inbox, INotificationDispatcher dispatcher, TimeProvider clock)
{
    /// <summary>Nobody wants to hear about chain lube at night (the club's time, India).</summary>
    private const int FromHour = 8, UntilHour = 21;

    /// <returns>How many reminders went out.</returns>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        if (clock.GetUtcNow().ToOffset(new TimeSpan(5, 30, 0)).Hour is < FromHour or >= UntilHour) return 0;

        var sent = 0;
        foreach (var r in await reminders.ListDueAsync(cancellationToken))
        {
            if (await inbox.ExistsAsync(r.NoticeId, r.MemberId, cancellationToken)) continue;
            var (title, body) = Text(r);
            // The key is also a Web Push topic, which may have 32 characters.
            await dispatcher.SendToMembersAsync([r.MemberId], new NotificationMessage(r.NoticeId, NotificationCategory.BikeReminder, title, body,
                new PushContent(body, $"/garage?bike={r.MotorcycleId}", r.NoticeId.ToString("N"))), cancellationToken);
            sent++;
        }
        return sent;
    }

    internal static (string Title, string Body) Text(DueBikeReminder r)
    {
        var name = r.Label ?? r.Kind switch
        {
            "ChainLube" => "Chain lube",
            "EngineOil" => "Engine oil change",
            "Service" => "Service",
            "Tyres" => "Tyre check",
            "BrakePads" => "Brake pad check",
            "AirFilter" => "Air filter",
            "Insurance" => "Insurance",
            "Puc" => "PUC certificate",
            _ => "Reminder"
        };
        var date = r.DueOn?.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        if (r.Kind is "Insurance" or "Puc" or "Document")
        {
            var when = r.DaysLeft switch { < 0 => "has expired", 0 => "expires today", 1 => "expires tomorrow", var days => $"expires in {days} days" };
            return ($"{name} {when}", $"{r.Bike}: valid until {date}. Once it's renewed, enter the new date in My garage.");
        }

        var parts = new List<string>();
        if (r.KmLeft is { } km && (km <= 0 || r.Stage == "Soon")) parts.Add(km > 0 ? Km($"about {km:N0} km to go") : km == 0 ? "due now" : Km($"{-km:N0} km over"));
        if (r.DaysLeft is { } left && (left <= 0 || (r.Stage == "Soon" && left <= 14))) parts.Add($"due on {date}");
        return ($"{name} due{(r.Stage == "Soon" ? " soon" : "")}", $"{r.Bike}: {string.Join(", ", parts)}. When it's done, mark it in My garage.");
    }

    private static string Km(FormattableString text) => FormattableString.Invariant(text);
}
