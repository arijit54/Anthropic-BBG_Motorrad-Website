using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;

namespace BBG.Members.Api.Endpoints;

/// <summary>REST endpoints for other services only (service token required, not routed by the gateway).</summary>
internal sealed class InternalMemberEndpoints : IEndpointModule
{
    public sealed record RosterRequest(List<Guid>? MemberIds);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/internal/members").WithTags("Internal").RequireAuthorization(Policies.Service);

        group.MapGet("/{memberId:guid}/contact", async (Guid memberId, IQueryHandler<GetContactQuery, MemberContactDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetContactQuery(memberId), ct)).ToHttpResult(c => Results.Ok(c)));

        group.MapGet("/contacts", async (int? page, int? pageSize, IQueryHandler<ListContactsQuery, Page<MemberContactDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListContactsQuery(page ?? 1, pageSize ?? 100), ct)).ToHttpResult(p => Results.Ok(p)));

        // What the Notifications service tells riders about, once per NoticeId.
        group.MapGet("/due-reminders", async (IQueryHandler<ListDueRemindersQuery, IReadOnlyList<DueReminderDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListDueRemindersQuery(), ct)).ToHttpResult(r => Results.Ok(r)));

        // A POST so a long list of ids fits: it only reads.
        group.MapPost("/roster", async (RosterRequest body, IQueryHandler<ListRosterQuery, IReadOnlyList<RosterMemberDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListRosterQuery(body.MemberIds ?? []), ct)).ToHttpResult(r => Results.Ok(r)));
    }
}
