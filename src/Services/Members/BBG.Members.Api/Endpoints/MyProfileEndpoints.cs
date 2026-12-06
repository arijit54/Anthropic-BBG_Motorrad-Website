using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;

namespace BBG.Members.Api.Endpoints;

internal sealed class MyProfileEndpoints : IEndpointModule
{
    public sealed record ProfileRequest(string FullName, string PhoneNumber, string? City);
    public sealed record MotorcycleRequest(string Make, string Model, int Year, string? RegistrationNumber);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/members/me").WithTags("My profile").RequireAuthorization();

        me.MapGet("/", async (ClaimsPrincipal user, IQueryHandler<GetProfileQuery, MemberProfileDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetProfileQuery(user.GetUserId()), ct)).ToHttpResult(p => Results.Ok(p)));

        me.MapPost("/", async (ProfileRequest body, ClaimsPrincipal user, ICommandHandler<CreateProfileCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new CreateProfileCommand(user.GetUserId(), user.GetEmail(), body.FullName, body.PhoneNumber, body.City), ct))
                .ToHttpResult(() => Results.Created("/api/members/me", null)));

        me.MapPut("/", async (ProfileRequest body, ClaimsPrincipal user, ICommandHandler<UpdateProfileCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new UpdateProfileCommand(user.GetUserId(), body.FullName, body.PhoneNumber, body.City), ct))
                .ToHttpResult(Results.NoContent));

        me.MapPost("/motorcycles", async (MotorcycleRequest body, ClaimsPrincipal user, ICommandHandler<AddMotorcycleCommand, Guid> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new AddMotorcycleCommand(user.GetUserId(), body.Make, body.Model, body.Year, body.RegistrationNumber), ct))
                .ToHttpResult(id => Results.Created($"/api/members/me/motorcycles/{id}", new { id })));

        me.MapDelete("/motorcycles/{motorcycleId:guid}", async (Guid motorcycleId, ClaimsPrincipal user, ICommandHandler<RemoveMotorcycleCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RemoveMotorcycleCommand(user.GetUserId(), motorcycleId), ct)).ToHttpResult(Results.NoContent));
    }
}
