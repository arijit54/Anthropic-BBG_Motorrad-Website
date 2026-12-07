using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Api;

public sealed record GalleryPhoto(
    Guid Id, string Caption, string? Place, int Width, int Height, string UploaderName,
    DateTimeOffset UploadedAt, DateTimeOffset? PublishedAt, string Status)
{
    public bool IsPublished => Status == "Published";
    public bool IsLandscape => Width >= Height * 1.25;
    public bool IsPortrait => Height > Width * 1.1;
}

public sealed record StorySummary(
    Guid Id, string Kind, string Title, string Summary, Guid? CoverPhotoId, string AuthorName, DateTimeOffset PublishedAt, int ReadMinutes);

public sealed record Story(
    Guid Id, string Kind, string Title, string Summary, string Body, Guid? CoverPhotoId, string AuthorName,
    DateTimeOffset PublishedAt, DateTimeOffset UpdatedAt, int ReadMinutes)
{
    public IEnumerable<string> Paragraphs => Body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public sealed class StoryForm
{
    public string Kind { get; set; } = "RideStory";
    public string Title { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public string Body { get; set; } = string.Empty;
    public Guid? CoverPhotoId { get; set; }

    public static StoryForm From(Story s) => new() { Kind = s.Kind, Title = s.Title, Summary = s.Summary, Body = s.Body, CoverPhotoId = s.CoverPhotoId };
}

/// <summary>A photo the browser has prepared for upload: two re-encoded sizes, held in the page until sent.</summary>
public sealed record PreparedPhoto(string Key, int Width, int Height, string Type, long ThumbBytes, long LargeBytes, string PreviewUrl);

public static class StoryKinds
{
    public static readonly (string Key, string Label)[] All =
    [
        ("RideStory", "Ride stories"),
        ("RoadSafety", "Road safety"),
        ("Wellness", "Mind & wellness"),
        ("ClubNews", "Club news"),
    ];

    public static string Label(string kind) => kind switch
    {
        "RideStory" => "Ride story",
        "RoadSafety" => "Road safety",
        "Wellness" => "Mind & wellness",
        "ClubNews" => "Club news",
        _ => kind,
    };
}

/// <summary>Where gallery images are served from: the gateway, so <c>&lt;img src&gt;</c> works without a token.</summary>
public sealed class GalleryImages(Uri gateway)
{
    public string Thumb(Guid photoId) => new Uri(gateway, $"api/community/photos/{photoId}/thumb").ToString();
    public string Large(Guid photoId) => new Uri(gateway, $"api/community/photos/{photoId}/large").ToString();

    /// <summary>A bike's photo in a rider's garage (Members service).</summary>
    public string BikeThumb(Guid photoId) => new Uri(gateway, $"api/members/photos/{photoId}/thumb").ToString();
    public string BikeLarge(Guid photoId) => new Uri(gateway, $"api/members/photos/{photoId}/large").ToString();

    /// <summary>A photo of listed gear (Gear service).</summary>
    public string GearThumb(Guid photoId) => new Uri(gateway, $"api/gear/photos/{photoId}/thumb").ToString();
    public string GearLarge(Guid photoId) => new Uri(gateway, $"api/gear/photos/{photoId}/large").ToString();

    /// <summary>A ride's poster (Rides service).</summary>
    public string PosterThumb(Guid posterId) => new Uri(gateway, $"api/rides/posters/{posterId}/thumb").ToString();
    public string PosterLarge(Guid posterId) => new Uri(gateway, $"api/rides/posters/{posterId}/large").ToString();
}

/// <summary>Builds the multipart body for a photo the browser prepared (photo-prep.js): both sizes plus its size.</summary>
internal static class PreparedPhotoUpload
{
    public const string Module = "./_content/BBG.Web.UI/js/photo-prep.js";

    public static async Task<MultipartFormDataContent> BuildAsync(IJSObjectReference module, PreparedPhoto photo, CancellationToken ct)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(photo.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)), "width" },
            { new StringContent(photo.Height.ToString(System.Globalization.CultureInfo.InvariantCulture)), "height" },
        };
        foreach (var size in new[] { "thumb", "large" })
        {
            var blob = await module.InvokeAsync<IJSStreamReference>("blob", ct, photo.Key, size);
            var bytes = new MemoryStream();
            await using (var stream = await blob.OpenReadStreamAsync(4 * 1024 * 1024, ct)) await stream.CopyToAsync(bytes, ct);
            bytes.Position = 0;
            var part = new StreamContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue(photo.Type);
            form.Add(part, size, $"{size}.{(photo.Type == "image/webp" ? "webp" : "jpg")}");
        }
        return form;
    }
}

public interface ICommunityApi
{
    Task<ApiResult<List<GalleryPhoto>>> ListPhotosAsync(DateTimeOffset? before = null, int take = 24, CancellationToken ct = default);
    Task<ApiResult<List<GalleryPhoto>>> ListMyPhotosAsync(CancellationToken ct = default);
    Task<ApiResult<List<GalleryPhoto>>> ListPendingPhotosAsync(CancellationToken ct = default);
    Task<ApiResult<GalleryPhoto>> SharePhotoAsync(PreparedPhoto photo, string caption, string? place, CancellationToken ct = default);
    Task<ApiResult> PublishPhotoAsync(Guid photoId, CancellationToken ct = default);
    Task<ApiResult> RemovePhotoAsync(Guid photoId, CancellationToken ct = default);

    Task<ApiResult<List<StorySummary>>> ListStoriesAsync(string? kind = null, int take = 20, CancellationToken ct = default);
    Task<ApiResult<Story>> GetStoryAsync(Guid storyId, CancellationToken ct = default);
    Task<ApiResult<Guid>> PublishStoryAsync(StoryForm form, CancellationToken ct = default);
    Task<ApiResult> EditStoryAsync(Guid storyId, StoryForm form, CancellationToken ct = default);
    Task<ApiResult> DeleteStoryAsync(Guid storyId, CancellationToken ct = default);
}

internal sealed class CommunityApi(HttpClient http, IJSRuntime js) : ICommunityApi
{
    private sealed record Created(Guid Id);

    public async Task<ApiResult<List<GalleryPhoto>>> ListPhotosAsync(DateTimeOffset? before = null, int take = 24, CancellationToken ct = default)
    {
        var url = $"api/community/photos?take={take}" + (before is { } b ? $"&before={Uri.EscapeDataString(b.ToString("O"))}" : "");
        return await ApiResponseReader.ReadAsync<List<GalleryPhoto>>(await http.GetAsync(url, ct), ct);
    }

    public async Task<ApiResult<List<GalleryPhoto>>> ListMyPhotosAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<GalleryPhoto>>(await http.GetAsync("api/community/photos/mine", ct), ct);

    public async Task<ApiResult<List<GalleryPhoto>>> ListPendingPhotosAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<GalleryPhoto>>(await http.GetAsync("api/community/photos/pending", ct), ct);

    public async Task<ApiResult<GalleryPhoto>> SharePhotoAsync(PreparedPhoto photo, string caption, string? place, CancellationToken ct = default)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", ct, PreparedPhotoUpload.Module);
        using var form = await PreparedPhotoUpload.BuildAsync(module, photo, ct);
        form.Add(new StringContent(caption), "caption");
        form.Add(new StringContent(place ?? string.Empty), "place");

        var result = await ApiResponseReader.ReadAsync<GalleryPhoto>(await http.PostAsync("api/community/photos", form, ct), ct);
        if (result.IsSuccess) await module.InvokeVoidAsync("discard", ct, photo.Key);
        return result;
    }

    public async Task<ApiResult> PublishPhotoAsync(Guid photoId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync($"api/community/photos/{photoId}/publish", null, ct), ct);

    public async Task<ApiResult> RemovePhotoAsync(Guid photoId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.DeleteAsync($"api/community/photos/{photoId}", ct), ct);

    public async Task<ApiResult<List<StorySummary>>> ListStoriesAsync(string? kind = null, int take = 20, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<StorySummary>>(
            await http.GetAsync($"api/community/stories?take={take}" + (string.IsNullOrEmpty(kind) ? "" : $"&kind={kind}"), ct), ct);

    public async Task<ApiResult<Story>> GetStoryAsync(Guid storyId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<Story>(await http.GetAsync($"api/community/stories/{storyId}", ct), ct);

    public async Task<ApiResult<Guid>> PublishStoryAsync(StoryForm form, CancellationToken ct = default)
    {
        var created = await ApiResponseReader.ReadAsync<Created>(await http.PostAsJsonAsync("api/community/stories", form, ct), ct);
        return new ApiResult<Guid>(created.Value?.Id ?? Guid.Empty, created.Error, created.Status);
    }

    public async Task<ApiResult> EditStoryAsync(Guid storyId, StoryForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync($"api/community/stories/{storyId}", form, ct), ct);

    public async Task<ApiResult> DeleteStoryAsync(Guid storyId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.DeleteAsync($"api/community/stories/{storyId}", ct), ct);
}
