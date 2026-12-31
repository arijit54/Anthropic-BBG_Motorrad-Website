using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;

namespace BBG.Members.Application.UseCases;

public sealed record GetRidingQuery(Guid MemberId) : IQuery<RidingDto>;

internal sealed class GetRidingHandler(IMemberReadModel members, TimeProvider clock) : IQueryHandler<GetRidingQuery, RidingDto>
{
    public async Task<Result<RidingDto>> HandleAsync(GetRidingQuery query, CancellationToken cancellationToken) =>
        await members.GetRidingAsync(query.MemberId, LeaderboardPeriod.MonthOf(clock.Today()), cancellationToken);
}

/// <summary>A ride from the rider's phone. Sent again (no answer the first time, or a new name), only the name can change.</summary>
public sealed record SaveRideLogCommand(Guid MemberId, Guid RideId, RideLog.Details Ride) : ICommand<RidingDto>;

internal sealed class SaveRideLogHandler(IMemberRepository members, IRideLogRepository rides, IMemberReadModel readModel, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<SaveRideLogCommand, RidingDto>
{
    public async Task<Result<RidingDto>> HandleAsync(SaveRideLogCommand command, CancellationToken cancellationToken)
    {
        if (await rides.GetAsync(command.RideId, cancellationToken) is { } known)
        {
            if (known.MemberId != command.MemberId) return RideLogErrors.InvalidNumbers;
            known.Rename(command.Ride.Name);
        }
        else
        {
            if (!await members.ExistsAsync(command.MemberId, cancellationToken)) return MemberErrors.NotFound;
            var ride = RideLog.Create(command.RideId, command.MemberId, command.Ride, clock.GetUtcNow());
            if (ride.IsFailure) return ride.Error;
            if (await rides.OverlapsAsync(command.MemberId, ride.Value.StartedAt, ride.Value.EndedAt, cancellationToken)) return RideLogErrors.Overlaps;
            rides.Add(ride.Value);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await readModel.GetRidingAsync(command.MemberId, LeaderboardPeriod.MonthOf(clock.Today()), cancellationToken);
    }
}

/// <summary>Safe to repeat: a ride that is already gone is no error.</summary>
public sealed record RemoveRideLogCommand(Guid MemberId, Guid RideId) : ICommand<RidingDto>;

internal sealed class RemoveRideLogHandler(IRideLogRepository rides, IMemberReadModel readModel, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RemoveRideLogCommand, RidingDto>
{
    public async Task<Result<RidingDto>> HandleAsync(RemoveRideLogCommand command, CancellationToken cancellationToken)
    {
        if (await rides.GetAsync(command.RideId, cancellationToken) is { } ride && ride.MemberId == command.MemberId)
        {
            rides.Remove(ride);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return await readModel.GetRidingAsync(command.MemberId, LeaderboardPeriod.MonthOf(clock.Today()), cancellationToken);
    }
}

public sealed record ShowOnLeaderboardCommand(Guid MemberId, bool Show) : ICommand;

internal sealed class ShowOnLeaderboardHandler(IMemberRepository members, IUnitOfWork unitOfWork) : ICommandHandler<ShowOnLeaderboardCommand>
{
    public async Task<Result> HandleAsync(ShowOnLeaderboardCommand command, CancellationToken cancellationToken)
    {
        if (await members.GetAsync(command.MemberId, cancellationToken) is not { } member) return MemberErrors.NotFound;
        member.ShowOnLeaderboard(command.Show);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public static class LeaderboardPeriod
{
    public static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    /// <summary>The first day that counts for "month" or "year"; null (all time) for anything else.</summary>
    public static DateOnly? From(string? period, DateOnly today) => period switch
    {
        "month" => MonthOf(today),
        "year" => new DateOnly(today.Year, 1, 1),
        _ => null
    };
}

/// <param name="Period">month, year or all.</param>
public sealed record GetLeaderboardQuery(Guid ViewerId, LeaderboardBy By, string? Period) : IQuery<IReadOnlyList<LeaderboardRowDto>>;

internal sealed class GetLeaderboardHandler(IMemberReadModel members, TimeProvider clock) : IQueryHandler<GetLeaderboardQuery, IReadOnlyList<LeaderboardRowDto>>
{
    public async Task<Result<IReadOnlyList<LeaderboardRowDto>>> HandleAsync(GetLeaderboardQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<LeaderboardRowDto>>.Success(
            await members.ListLeaderboardAsync(query.By, LeaderboardPeriod.From(query.Period, clock.Today()), query.ViewerId, cancellationToken));
}
