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
