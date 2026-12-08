using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;

namespace BBG.Registrations.Application.UseCases;

public sealed record GetMyRegistrationQuery(Guid RegistrationId, Guid MemberId) : IQuery<RegistrationDto>;

internal sealed class GetMyRegistrationHandler(IRegistrationReadModel readModel) : IQueryHandler<GetMyRegistrationQuery, RegistrationDto>
{
    public async Task<Result<RegistrationDto>> HandleAsync(GetMyRegistrationQuery query, CancellationToken cancellationToken) =>
        await readModel.GetForMemberAsync(query.RegistrationId, query.MemberId, cancellationToken) is { } dto ? dto : RegistrationErrors.NotFound;
}

public sealed record ListMyRegistrationsQuery(Guid MemberId) : IQuery<IReadOnlyList<RegistrationDto>>;

internal sealed class ListMyRegistrationsHandler(IRegistrationReadModel readModel) : IQueryHandler<ListMyRegistrationsQuery, IReadOnlyList<RegistrationDto>>
{
    public async Task<Result<IReadOnlyList<RegistrationDto>>> HandleAsync(ListMyRegistrationsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RegistrationDto>>.Success(await readModel.ListForMemberAsync(query.MemberId, cancellationToken));
}

/// <summary>Who holds a confirmed seat on a ride. Read by the Tracking service to decide who may share and see live positions.</summary>
public sealed record ListConfirmedRidersQuery(Guid RideId) : IQuery<IReadOnlyList<Guid>>;

internal sealed class ListConfirmedRidersHandler(IRegistrationReadModel readModel) : IQueryHandler<ListConfirmedRidersQuery, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> HandleAsync(ListConfirmedRidersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<Guid>>.Success(await readModel.ListConfirmedMemberIdsAsync(query.RideId, cancellationToken));
}

/// <summary>Who's riding on a ride, as <paramref name="ViewerId"/> may see it. <paramref name="IsAdmin"/>: a club captain.</summary>
public sealed record GetRideRosterQuery(Guid RideId, Guid ViewerId, bool IsAdmin) : IQuery<RideRosterDto>;

internal sealed class GetRideRosterHandler(IRegistrationReadModel readModel, IRideCatalog rides, IMemberDirectory members)
    : IQueryHandler<GetRideRosterQuery, RideRosterDto>
{
    public async Task<Result<RideRosterDto>> HandleAsync(GetRideRosterQuery query, CancellationToken cancellationToken)
    {
        var entries = await readModel.ListActiveForRideAsync(query.RideId, cancellationToken);
        var mine = entries.FirstOrDefault(e => e.MemberId == query.ViewerId);

        // The club's captains see every list; otherwise the ride's own captain does (the Rides service knows who that is).
        var asCaptain = query.IsAdmin;
        if (!asCaptain)
        {
            var ride = await rides.FindRideAsync(query.RideId, cancellationToken);
            if (ride.IsFailure) return ride.Error;
            if (ride.Value is null) return RegistrationErrors.RideNotFound;
            asCaptain = ride.Value.CaptainId == query.ViewerId;
        }
        if (!asCaptain && mine is null) return RegistrationErrors.RosterForbidden;

        var shown = asCaptain ? entries : entries.Where(e => e.Status == RegistrationStatus.Confirmed).ToList();
        var contacts = await members.GetRidersAsync(shown.Select(e => e.MemberId).ToList(), cancellationToken);
        if (contacts.IsFailure) return contacts.Error;
        var byId = contacts.Value.ToDictionary(c => c.Id);

        var riders = shown
            .OrderBy(e => e.Status switch { RegistrationStatus.Confirmed => 0, RegistrationStatus.Pending => 1, _ => 2 })
            .ThenBy(e => e.Status == RegistrationStatus.Waitlisted ? e.WaitlistPosition : 0)
            .ThenBy(e => e.SubmittedAt)
            .Select(e =>
            {
                var c = byId.GetValueOrDefault(e.MemberId);
                return new RosterRiderDto(
                    e.MemberId, c?.FullName ?? "A rider", c?.City, c?.Handle, e.Status.ToString(), e.WaitlistPosition, e.SubmittedAt,
                    asCaptain ? c?.PhoneNumber : null, e.MemberId == query.ViewerId);
            })
            .ToList();

        return new RideRosterDto(
            asCaptain, riders,
            entries.Count(e => e.Status == RegistrationStatus.Waitlisted),
            entries.Count(e => e.Status == RegistrationStatus.Pending));
    }
}
