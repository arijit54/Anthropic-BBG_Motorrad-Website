using System.Globalization;
using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Community.Application.Abstractions;
using BBG.Community.Application.UseCases;
using BBG.Community.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace BBG.Community.Api.Endpoints;

internal sealed class PhotoEndpoints : IEndpointModule
{
    /// <summary>Both sizes plus the caption: well under this once the browser has prepared them.</summary>
    private const long MaxUploadBytes = Photo.MaxLargeBytes + Photo.MaxThumbBytes + 64 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var photos = app.MapGroup("/api/community/photos").WithTags("Gallery");

        photos.MapGet("/", async (DateTimeOffset? before, int? take, IQueryHandler<ListPhotosQuery, IReadOnlyList<PhotoDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListPhotosQuery(before, take ?? 24), ct)).ToHttpResult(p => Results.Ok(p)))
            .AllowAnonymous();

        photos.MapGet("/mine", async (ClaimsPrincipal user, IQueryHandler<ListMyPhotosQuery, IReadOnlyList<PhotoDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListMyPhotosQuery(user.GetUserId()), ct)).ToHttpResult(p => Results.Ok(p)))
            .RequireAuthorization();

        photos.MapGet("/pending", async (IQueryHandler<ListPendingPhotosQuery, IReadOnlyList<PhotoDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListPendingPhotosQuery(), ct)).ToHttpResult(p => Results.Ok(p)))
            .RequireAuthorization(Policies.Admin);

        // multipart/form-data: caption, place, width, height, thumb, large. Read by hand, so no antiforgery binding applies:
        // the API is called with a bearer token, never with cookies.
        photos.MapPost("/", async (HttpRequest request, ClaimsPrincipal user, ICommandHandler<SharePhotoCommand, PhotoDto> handler, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return Results.Problem(statusCode: 415, title: "community.form_expected", detail: "Send the photo as multipart/form-data.");
                var form = await request.ReadFormAsync(ct);
                var command = new SharePhotoCommand(
                    form["caption"].ToString(), form["place"].ToString(),
                    Int(form["width"]), Int(form["height"]),
                    await ReadAsync(form.Files["thumb"], ct), await ReadAsync(form.Files["large"], ct),
                    user.ToViewer());
                return (await handler.HandleAsync(command, ct)).ToHttpResult(p => Results.Created($"/api/community/photos/{p.Id}", p));
            })
            .RequireAuthorization()
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadBytes));

        photos.MapPost("/{photoId:guid}/publish", async (Guid photoId, ICommandHandler<PublishPhotoCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new PublishPhotoCommand(photoId), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        photos.MapDelete("/{photoId:guid}", async (Guid photoId, ClaimsPrincipal user, ICommandHandler<RemovePhotoCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RemovePhotoCommand(photoId, user.ToViewer()), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        // The image itself, for <img src>. A photo's bytes never change, so a published one is cached for a year.
        // Photos waiting for review are served only by their unguessable id (to the rider who shared them and the
        // captains' review queue) and are never cached.
        photos.MapGet("/{photoId:guid}/{variant}", async (Guid photoId, string variant, HttpContext http,
                IQueryHandler<GetPhotoImageQuery, ImageDto> handler, CancellationToken ct) =>
            {
                if (!Enum.TryParse<ImageVariant>(variant, ignoreCase: true, out var size) || !Enum.IsDefined(size)) return Results.NotFound();
                var result = await handler.HandleAsync(new GetPhotoImageQuery(photoId, size), ct);
                if (result.IsFailure) return result.Error.ToProblem();

                http.Response.Headers[HeaderNames.CacheControl] = result.Value.Published ? "public, max-age=31536000, immutable" : "private, no-store";
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                return Results.File(result.Value.Data, result.Value.ContentType);
            })
            .AllowAnonymous();
    }

    private static int Int(string? value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<ImageFile> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0 || file.Length > Photo.MaxLargeBytes) return new ImageFile([], file?.ContentType ?? string.Empty);
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return new ImageFile(buffer.ToArray(), file.ContentType);
    }
}

internal static class ViewerExtensions
{
    public static Viewer ToViewer(this ClaimsPrincipal user) =>
        new(user.GetUserId(), user.FindFirstValue(ClaimNames.Name) ?? string.Empty, user.IsInRole(Roles.Admin));
}
