using System.Globalization;
using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using BBG.Members.Domain;
using Microsoft.AspNetCore.Mvc;

namespace BBG.Members.Api.Endpoints;

internal sealed class MyProfileEndpoints : IEndpointModule
{
    public sealed record ProfileRequest(string FullName, string PhoneNumber, string? City);
    public sealed record MotorcycleRequest(string Make, string Model, int Year, string? RegistrationNumber, string? Nickname, string? Story);
    public sealed record ShowcaseRequest(bool IsPublic, string? Handle, string? Bio, int? RidingSince);

    /// <summary>Both sizes plus the form fields: well under this once the browser has prepared them.</summary>
    private const long MaxUploadBytes = MotorcyclePhoto.MaxLargeBytes + MotorcyclePhoto.MaxThumbBytes + 16 * 1024;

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
            (await handler.HandleAsync(new AddMotorcycleCommand(user.GetUserId(), body.Make, body.Model, body.Year, body.RegistrationNumber, body.Nickname, body.Story), ct))
                .ToHttpResult(id => Results.Created($"/api/members/me/motorcycles/{id}", new { id })));

        me.MapDelete("/motorcycles/{motorcycleId:guid}", async (Guid motorcycleId, ClaimsPrincipal user, ICommandHandler<RemoveMotorcycleCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RemoveMotorcycleCommand(user.GetUserId(), motorcycleId), ct)).ToHttpResult(Results.NoContent));

        me.MapPut("/showcase", async (ShowcaseRequest body, ClaimsPrincipal user, ICommandHandler<UpdateShowcaseCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new UpdateShowcaseCommand(user.GetUserId(), body.IsPublic, body.Handle, body.Bio, body.RidingSince), ct))
                .ToHttpResult(Results.NoContent));

        me.MapPut("/motorcycles/{motorcycleId:guid}", async (Guid motorcycleId, MotorcycleRequest body, ClaimsPrincipal user,
                ICommandHandler<UpdateMotorcycleCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new UpdateMotorcycleCommand(user.GetUserId(), motorcycleId, body.Make, body.Model, body.Year,
                body.RegistrationNumber, body.Nickname, body.Story), ct)).ToHttpResult(Results.NoContent));

        // multipart/form-data: width, height, thumb, large. Read by hand, so no antiforgery binding applies:
        // the API is called with a bearer token, never with cookies.
        me.MapPut("/motorcycles/{motorcycleId:guid}/photo", async (Guid motorcycleId, HttpRequest request, ClaimsPrincipal user,
                ICommandHandler<SetMotorcyclePhotoCommand, Guid> handler, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return Results.Problem(statusCode: 415, title: "members.form_expected", detail: "Send the photo as multipart/form-data.");
                var form = await request.ReadFormAsync(ct);
                var command = new SetMotorcyclePhotoCommand(user.GetUserId(), motorcycleId, Int(form["width"]), Int(form["height"]),
                    await ReadAsync(form.Files["thumb"], ct), await ReadAsync(form.Files["large"], ct));
                return (await handler.HandleAsync(command, ct)).ToHttpResult(id => Results.Ok(new { photoId = id }));
            })
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadBytes));

        me.MapDelete("/motorcycles/{motorcycleId:guid}/photo", async (Guid motorcycleId, ClaimsPrincipal user,
                ICommandHandler<RemoveMotorcyclePhotoCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RemoveMotorcyclePhotoCommand(user.GetUserId(), motorcycleId), ct)).ToHttpResult(Results.NoContent));
    }

    private static int Int(string? value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<ImageFile> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0 || file.Length > MotorcyclePhoto.MaxLargeBytes) return new ImageFile([], file?.ContentType ?? string.Empty);
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return new ImageFile(buffer.ToArray(), file.ContentType);
    }
}
