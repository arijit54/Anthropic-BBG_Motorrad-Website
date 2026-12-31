using Microsoft.JSInterop;

namespace BBG.Web.UI.Riding;

/// <summary>Hands a picture to whatever the phone shares with.</summary>
public interface IPictureShare
{
    /// <summary>False when this device can't share pictures; the page then offers a download.</summary>
    Task<bool> ShareAsync(byte[] picture, string fileName, string title);
}

/// <summary>A ride's picture as drawn by wwwroot/js/ride-picture.js; its bytes stay there until needed.</summary>
public sealed record RidePicture(string Key, string PreviewUrl);

/// <summary>Draws a ride's picture in the browser and shares it, saves it, or gets it ready for the club's gallery.</summary>
public sealed class RidePictures(IJSRuntime js, IServiceProvider services)
{
    private readonly IPictureShare? _phone = (IPictureShare?)services.GetService(typeof(IPictureShare));
    private IJSObjectReference? _module;

    /// <summary>Only what its rider may want others to see: no top speed, no g-force, and the track without its ends.</summary>
    public async Task<RidePicture?> DrawAsync(DayRide ride, string? geometry, string? rider)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<RidePicture?>("draw", new
            {
                Track = RideLine.WithoutEnds(geometry),
                ride.Name,
                Rider = rider,
                Date = Api.RideText.Date(ride.StartedAt),
                Km = Api.RideText.Km(ride.Km),
                Numbers = new[]
                {
                    new[] { "Riding time", Api.RideText.Time(TimeSpan.FromMinutes(ride.MovingMinutes)) },
                    ["Climbed", $"{Api.RideText.Number(ride.ClimbMetres)} m"],
                    ride.HighestMetres is >= 1000 and { } top ? ["Highest point", $"{Api.RideText.Number(top)} m"] : ["Stops", ride.Stops.ToString(System.Globalization.CultureInfo.InvariantCulture)]
                }
            });
        }
        catch (JSException) { return null; }
    }

    /// <summary>False when it had to be saved as a file instead.</summary>
    public async Task<bool> ShareAsync(RidePicture picture, string title)
    {
        var module = await ModuleAsync();
        if (_phone is null) return await module.InvokeAsync<bool>("share", picture.Key, title);
        await using var stream = await (await module.InvokeAsync<IJSStreamReference>("bytes", picture.Key)).OpenReadStreamAsync(8 * 1024 * 1024);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes);
        return await _phone.ShareAsync(bytes.ToArray(), "bbg-ride.jpg", title);
    }

    public async Task<Api.PreparedPhoto?> ForGalleryAsync(RidePicture picture) =>
        await (await ModuleAsync()).InvokeAsync<Api.PreparedPhoto?>("forGallery", picture.Key);

    public async Task DiscardAsync(RidePicture picture)
    {
        try { await (await ModuleAsync()).InvokeVoidAsync("discard", picture.Key); }
        catch (JSException) { }
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/BBG.Web.UI/js/ride-picture.js");
}
