using System.Globalization;
using System.Security.Claims;
using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Application.UseCases;
using BBG.Gear.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace BBG.Gear.Api.Endpoints;

/// <summary>What the owner sends when listing or changing gear. Category and condition are names (e.g. "Jacket", "LikeNew").</summary>
public sealed record ListingRequest(
    string Title, string? Description, string Category, string Condition, string? Size, string? City,
    int? RentPerDay, int? Deposit, int? SalePrice)
{
    public ListingDetails ToDetails() => new(
        Title, Description, Parse<GearCategory>(Category), Parse<GearCondition>(Condition), Size, City, RentPerDay, Deposit, SalePrice);

    // An unknown name becomes an undefined value, which the domain refuses with a clear message.
    private static T Parse<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : (T)(object)(-1);
}

public sealed record RejectRequest(string Reason);
public sealed record InterestRequest(string? Message);

internal sealed class GearEndpoints : IEndpointModule
{
    /// <summary>Both sizes of one photo: well under this once the browser has prepared them.</summary>
    private const long MaxUploadBytes = GearPhoto.MaxLargeBytes + GearPhoto.MaxThumbBytes + 64 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var gear = app.MapGroup("/api/gear/listings").WithTags("Gear");

        // ---------- Browsing (anyone) ----------
        gear.MapGet("/", async (string? category, string? offer, string? search,
                IQueryHandler<BrowseGearQuery, IReadOnlyList<GearListingSummaryDto>> handler, CancellationToken ct) =>
            {
                GearCategory? kind = Enum.TryParse<GearCategory>(category, true, out var c) && Enum.IsDefined(c) ? c : null;
                var filter = new GearFilter(kind, offer is "rent" or "sale" ? offer : null, search);
                return (await handler.HandleAsync(new BrowseGearQuery(filter), ct)).ToHttpResult(l => Results.Ok(l));
            })
            .AllowAnonymous();

        gear.MapGet("/{listingId:guid}", async (Guid listingId, ClaimsPrincipal user, IQueryHandler<GetListingQuery, GearListingDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetListingQuery(listingId, user.ToViewerOrNull()), ct)).ToHttpResult(l => Results.Ok(l)))
            .AllowAnonymous();

        // ---------- The rider's own ----------
        gear.MapGet("/mine", async (ClaimsPrincipal user, IQueryHandler<ListMyListingsQuery, IReadOnlyList<GearListingSummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListMyListingsQuery(user.GetUserId()), ct)).ToHttpResult(l => Results.Ok(l)))
            .RequireAuthorization();

        gear.MapGet("/interested", async (ClaimsPrincipal user, IQueryHandler<ListMyInterestsQuery, IReadOnlyList<GearListingSummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListMyInterestsQuery(user.GetUserId()), ct)).ToHttpResult(l => Results.Ok(l)))
            .RequireAuthorization();

        gear.MapPost("/", async (ListingRequest body, ClaimsPrincipal user, ICommandHandler<CreateListingCommand, Guid> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new CreateListingCommand(body.ToDetails(), user.ToViewer()), ct))
                    .ToHttpResult(id => Results.Created($"/api/gear/listings/{id}", new { id })))
            .RequireAuthorization();

        gear.MapPut("/{listingId:guid}", async (Guid listingId, ListingRequest body, ClaimsPrincipal user, ICommandHandler<EditListingCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new EditListingCommand(listingId, body.ToDetails(), user.ToViewer()), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        gear.MapPost("/{listingId:guid}/close", async (Guid listingId, ClaimsPrincipal user, ICommandHandler<CloseListingCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new CloseListingCommand(listingId, user.ToViewer()), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        // multipart/form-data: width, height, thumb, large (as prepared by the browser). Read by hand, so no antiforgery
        // binding applies: the API is called with a bearer token, never with cookies.
        gear.MapPost("/{listingId:guid}/photos", async (Guid listingId, HttpRequest request, ClaimsPrincipal user,
                ICommandHandler<AddPhotoCommand, GearPhotoDto> handler, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return Results.Problem(statusCode: 415, title: "gear.form_expected", detail: "Send the photo as multipart/form-data.");
                var form = await request.ReadFormAsync(ct);
                var command = new AddPhotoCommand(listingId, Int(form["width"]), Int(form["height"]),
                    await ReadAsync(form.Files["thumb"], ct), await ReadAsync(form.Files["large"], ct), user.ToViewer());
                return (await handler.HandleAsync(command, ct)).ToHttpResult(p => Results.Ok(p));
            })
            .RequireAuthorization()
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadBytes));

        gear.MapDelete("/{listingId:guid}/photos/{photoId:guid}", async (Guid listingId, Guid photoId, ClaimsPrincipal user,
                ICommandHandler<RemovePhotoCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RemovePhotoCommand(listingId, photoId, user.ToViewer()), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        // Who is interested, with phone numbers: the owner and captains only (checked in the use case).
        gear.MapGet("/{listingId:guid}/interests", async (Guid listingId, ClaimsPrincipal user,
                IQueryHandler<ListInterestsQuery, IReadOnlyList<GearInterestDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListInterestsQuery(listingId, user.ToViewer()), ct)).ToHttpResult(l => Results.Ok(l)))
            .RequireAuthorization();

        // ---------- Interested riders ----------
        gear.MapPut("/{listingId:guid}/interest", async (Guid listingId, InterestRequest body, ClaimsPrincipal user,
                ICommandHandler<ShowInterestCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ShowInterestCommand(listingId, body.Message, user.ToViewer()), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        gear.MapDelete("/{listingId:guid}/interest", async (Guid listingId, ClaimsPrincipal user, ICommandHandler<WithdrawInterestCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new WithdrawInterestCommand(listingId, user.ToViewer()), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization();

        // ---------- Captains ----------
        gear.MapGet("/pending", async (IQueryHandler<ListPendingQuery, IReadOnlyList<GearListingSummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListPendingQuery(), ct)).ToHttpResult(l => Results.Ok(l)))
            .RequireAuthorization(Policies.Admin);

        gear.MapPost("/{listingId:guid}/approve", async (Guid listingId, ICommandHandler<ApproveListingCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ApproveListingCommand(listingId), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        gear.MapPost("/{listingId:guid}/reject", async (Guid listingId, RejectRequest body, ICommandHandler<RejectListingCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RejectListingCommand(listingId, body.Reason), ct)).ToHttpResult(Results.NoContent))
            .RequireAuthorization(Policies.Admin);

        // The image itself, for <img src>. Photos of approved listings are cached for a year (a photo's bytes never
        // change); others are served only by their unguessable id (owner, captains) and never cached.
        app.MapGet("/api/gear/photos/{photoId:guid}/{variant}", async (Guid photoId, string variant, HttpContext http,
                IQueryHandler<GetPhotoImageQuery, ImageDto> handler, CancellationToken ct) =>
            {
                if (!Enum.TryParse<ImageVariant>(variant, ignoreCase: true, out var size) || !Enum.IsDefined(size)) return Results.NotFound();
                var result = await handler.HandleAsync(new GetPhotoImageQuery(photoId, size), ct);
                if (result.IsFailure) return result.Error.ToProblem();

                http.Response.Headers[HeaderNames.CacheControl] = result.Value.Public ? "public, max-age=31536000, immutable" : "private, no-store";
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                return Results.File(result.Value.Data, result.Value.ContentType);
            })
            .AllowAnonymous()
            .WithTags("Gear");
    }

    private static int Int(string? value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<ImageFile> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0 || file.Length > GearPhoto.MaxLargeBytes) return new ImageFile([], file?.ContentType ?? string.Empty);
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return new ImageFile(buffer.ToArray(), file.ContentType);
    }
}

internal static class ViewerExtensions
{
    public static Viewer ToViewer(this ClaimsPrincipal user) =>
        new(user.GetUserId(), user.FindFirstValue(ClaimNames.Name) ?? string.Empty, user.IsInRole(Roles.Admin));

    public static Viewer? ToViewerOrNull(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.ToViewer() : null;
}
