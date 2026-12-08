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

public sealed record ListRidersQuery(string? Search, int PageNumber, int PageSize) : IQuery<Page<RiderCardDto>>;

internal sealed class ListRidersHandler(IMemberReadModel readModel) : IQueryHandler<ListRidersQuery, Page<RiderCardDto>>
{
    public const int MaxPageSize = 48;

    public async Task<Result<Page<RiderCardDto>>> HandleAsync(ListRidersQuery query, CancellationToken cancellationToken)
    {
        if (query.PageNumber is < 1 or > 1000 || query.PageSize is < 1 or > MaxPageSize)
        {
            return Error.Validation("members.invalid_paging", $"Page must be 1-1000 and page size 1-{MaxPageSize}.");
        }

        var search = query.Search?.Trim();
        if (search is { Length: > 60 }) search = search[..60];
        return await readModel.ListPublicRidersAsync(string.IsNullOrEmpty(search) ? null : search, query.PageNumber, query.PageSize, cancellationToken);
    }
}

public sealed record GetRiderQuery(string Handle) : IQuery<RiderProfileDto>;

internal sealed class GetRiderHandler(IMemberReadModel readModel) : IQueryHandler<GetRiderQuery, RiderProfileDto>
{
    public async Task<Result<RiderProfileDto>> HandleAsync(GetRiderQuery query, CancellationToken cancellationToken)
    {
        var handle = Member.NormaliseHandle(query.Handle);
        if (handle is null || handle.Length > Member.MaxHandleLength) return MemberErrors.RiderNotFound;
        return await readModel.GetPublicRiderAsync(handle, cancellationToken) is { } rider ? rider : MemberErrors.RiderNotFound;
    }
}

public sealed record GetMotorcyclePhotoQuery(Guid PhotoId, PhotoVariant Variant) : IQuery<PhotoFileDto>;

internal sealed class GetMotorcyclePhotoHandler(IMemberReadModel readModel) : IQueryHandler<GetMotorcyclePhotoQuery, PhotoFileDto>
{
    public async Task<Result<PhotoFileDto>> HandleAsync(GetMotorcyclePhotoQuery query, CancellationToken cancellationToken) =>
        await readModel.GetPhotoAsync(query.PhotoId, query.Variant, cancellationToken) is { } photo ? photo : MemberErrors.PhotoNotFound;
}

/// <summary>Several riders at once, for a ride's list in the Registrations service. Unknown ids are left out.</summary>
public sealed record ListRosterQuery(IReadOnlyCollection<Guid> MemberIds) : IQuery<IReadOnlyList<RosterMemberDto>>;

internal sealed class ListRosterHandler(IMemberReadModel readModel) : IQueryHandler<ListRosterQuery, IReadOnlyList<RosterMemberDto>>
{
    public const int MaxMembers = 500;

    public async Task<Result<IReadOnlyList<RosterMemberDto>>> HandleAsync(ListRosterQuery query, CancellationToken cancellationToken)
    {
        var ids = query.MemberIds.Distinct().ToList();
        if (ids.Count > MaxMembers) return Error.Validation("members.too_many", $"Ask for at most {MaxMembers} riders at once.");
        return ids.Count == 0
            ? Result<IReadOnlyList<RosterMemberDto>>.Success([])
            : Result<IReadOnlyList<RosterMemberDto>>.Success(await readModel.ListRosterAsync(ids, cancellationToken));
    }
}
