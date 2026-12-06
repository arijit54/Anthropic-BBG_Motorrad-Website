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
