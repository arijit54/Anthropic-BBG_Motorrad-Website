using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;

namespace BBG.Members.Application.UseCases;

public sealed record GetProfileQuery(Guid MemberId) : IQuery<MemberProfileDto>;

internal sealed class GetProfileHandler(IMemberReadModel readModel) : IQueryHandler<GetProfileQuery, MemberProfileDto>
{
    public async Task<Result<MemberProfileDto>> HandleAsync(GetProfileQuery query, CancellationToken cancellationToken) =>
        await readModel.GetProfileAsync(query.MemberId, cancellationToken) is { } profile ? profile : MemberErrors.NotFound;
}

public sealed record GetContactQuery(Guid MemberId) : IQuery<MemberContactDto>;

internal sealed class GetContactHandler(IMemberReadModel readModel) : IQueryHandler<GetContactQuery, MemberContactDto>
{
    public async Task<Result<MemberContactDto>> HandleAsync(GetContactQuery query, CancellationToken cancellationToken) =>
        await readModel.GetContactAsync(query.MemberId, cancellationToken) is { } contact ? contact : MemberErrors.NotFound;
}

public sealed record ListContactsQuery(int PageNumber, int PageSize) : IQuery<Page<MemberContactDto>>;

internal sealed class ListContactsHandler(IMemberReadModel readModel) : IQueryHandler<ListContactsQuery, Page<MemberContactDto>>
{
    public const int MaxPageSize = 200;

    public async Task<Result<Page<MemberContactDto>>> HandleAsync(ListContactsQuery query, CancellationToken cancellationToken)
    {
        if (query.PageNumber < 1 || query.PageSize is < 1 or > MaxPageSize)
        {
            return Error.Validation("members.invalid_paging", $"Page must be >= 1 and page size 1-{MaxPageSize}.");
        }

        return await readModel.ListContactsAsync(query.PageNumber, query.PageSize, cancellationToken);
    }
}
