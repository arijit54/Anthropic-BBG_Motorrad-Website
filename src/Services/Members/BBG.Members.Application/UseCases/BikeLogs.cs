using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;

namespace BBG.Members.Application.UseCases;

internal static class ClubDay
{
    /// <summary>Today where the club rides (India has no daylight saving time); the servers run on UTC.</summary>
    public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(new TimeSpan(5, 30, 0)).DateTime);
}

public sealed record ListBikeLogsQuery(Guid MemberId) : IQuery<IReadOnlyList<BikeLogDto>>;

internal sealed class ListBikeLogsHandler(IBikeLogRepository logs, TimeProvider clock) : IQueryHandler<ListBikeLogsQuery, IReadOnlyList<BikeLogDto>>
{
    public async Task<Result<IReadOnlyList<BikeLogDto>>> HandleAsync(ListBikeLogsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<BikeLogDto>>.Success([.. (await logs.ListAsync(query.MemberId, cancellationToken)).Select(l => BikeLogView.Of(l, clock.Today()))]);
}

/// <summary>One change to a bike's logbook; answers with the logbook as it is now.</summary>
/// <param name="Change">The change, given the day it is for the rider.</param>
public sealed record ChangeBikeLogCommand(Guid MemberId, Guid MotorcycleId, Func<BikeLog, DateOnly, Result> Change) : ICommand<BikeLogDto>;

internal sealed class ChangeBikeLogHandler(IMemberRepository members, IBikeLogRepository logs, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ChangeBikeLogCommand, BikeLogDto>
{
    public async Task<Result<BikeLogDto>> HandleAsync(ChangeBikeLogCommand command, CancellationToken cancellationToken)
    {
        var log = await logs.GetAsync(command.MotorcycleId, cancellationToken);
        if (log is null)
        {
            var member = await members.GetAsync(command.MemberId, cancellationToken);
            if (member is null || member.Motorcycles.All(m => m.Id != command.MotorcycleId)) return MemberErrors.MotorcycleNotFound;
            log = new BikeLog(command.MotorcycleId, command.MemberId);
            logs.Add(log);
        }
        else if (log.MemberId != command.MemberId) return MemberErrors.MotorcycleNotFound;

        var changed = command.Change(log, clock.Today());
        if (changed.IsFailure) return changed.Error;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return BikeLogView.Of(log, clock.Today());
    }
}

public sealed record ListDueRemindersQuery : IQuery<IReadOnlyList<DueReminderDto>>;

internal sealed class ListDueRemindersHandler(IMemberReadModel members, TimeProvider clock) : IQueryHandler<ListDueRemindersQuery, IReadOnlyList<DueReminderDto>>
{
    public async Task<Result<IReadOnlyList<DueReminderDto>>> HandleAsync(ListDueRemindersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<DueReminderDto>>.Success(await members.ListDueRemindersAsync(clock.Today(), cancellationToken));
}

internal static class BikeLogView
{
    private const int MonthsShown = 6;

    public static BikeLogDto Of(BikeLog log, DateOnly today)
    {
        var mileage = Mileage.Of(log.Fills);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var months = Enumerable.Range(0, MonthsShown).Select(back => thisMonth.AddMonths(-back)).Select(month =>
        {
            var fills = log.Fills.Where(f => f.On.Year == month.Year && f.On.Month == month.Month).ToList();
            return new MonthSpendDto(month, fills.Sum(f => f.Cost ?? 0), fills.Sum(f => f.Litres));
        }).ToList();

        return new BikeLogDto(log.Id, log.OdometerKm, log.OdometerOn,
            mileage.AverageKmPerLitre, mileage.LastKmPerLitre, mileage.BestKmPerLitre, mileage.CostPerKm, months,
            [.. log.Fills.OrderByDescending(f => f.OdometerKm).Select(f => new FuelFillDto(f.Id, f.On, f.OdometerKm, f.Litres, f.Cost, f.FullTank, f.MissedBefore,
                mileage.KmPerLitre.TryGetValue(f.Id, out var value) ? value : null))],
            [.. log.Reminders.Select(r => new BikeReminderDto(r.Id, r.Kind, r.Label, r.EveryKm, r.EveryMonths, r.DoneOn, r.DoneKm, r.ExpiresOn, r.DueOn, r.DueKm,
                    r.StageAt(log.OdometerKm, today)))
                .OrderByDescending(r => r.Stage).ThenBy(r => r.DueOn ?? DateOnly.MaxValue).ThenBy(r => r.DueKm)]);
    }
}
