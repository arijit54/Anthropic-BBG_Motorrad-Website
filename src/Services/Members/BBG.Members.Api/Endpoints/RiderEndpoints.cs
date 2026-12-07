using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.Members.Application.Abstractions;
using BBG.Members.Application.UseCases;
using BBG.Members.Domain;
using Microsoft.Net.Http.Headers;

namespace BBG.Members.Api.Endpoints;

/// <summary>The public side of the club: riders who chose to show a profile, and their bikes. Open to everyone.</summary>
internal sealed class RiderEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var riders = app.MapGroup("/api/members/riders").WithTags("Riders").AllowAnonymous();

        riders.MapGet("/", async (string? q, int? page, int? pageSize, IQueryHandler<ListRidersQuery, Page<RiderCardDto>> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListRidersQuery(q, page ?? 1, pageSize ?? 24), ct)).ToHttpResult(p => Results.Ok(p)));

        riders.MapGet("/{handle}", async (string handle, IQueryHandler<GetRiderQuery, RiderProfileDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetRiderQuery(handle), ct)).ToHttpResult(r => Results.Ok(r)));

        // A bike's photo, for <img src>. A new photo gets a new id, so the bytes behind an address never change: a public
        // rider's photos are cached for a year. A private rider's are served only by their unguessable id (to the rider's
        // own garage) and never cached.
        app.MapGet("/api/members/photos/{photoId:guid}/{variant}", async (Guid photoId, string variant, HttpContext http,
                IQueryHandler<GetMotorcyclePhotoQuery, PhotoFileDto> handler, CancellationToken ct) =>
            {
                if (!Enum.TryParse<PhotoVariant>(variant, ignoreCase: true, out var size) || !Enum.IsDefined(size)) return Results.NotFound();
                var result = await handler.HandleAsync(new GetMotorcyclePhotoQuery(photoId, size), ct);
                if (result.IsFailure) return result.Error.ToProblem();

                http.Response.Headers[HeaderNames.CacheControl] = result.Value.Public ? "public, max-age=31536000, immutable" : "private, no-store";
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                return Results.File(result.Value.Data, result.Value.ContentType);
            })
            .WithTags("Riders")
            .AllowAnonymous();
    }
}
