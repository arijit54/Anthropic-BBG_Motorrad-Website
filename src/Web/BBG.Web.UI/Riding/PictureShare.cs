using System.Globalization;
using BBG.Web.UI.Api;
using BBG.Web.UI.Tracking;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Riding;

/// <summary>Hands a picture to whatever the phone shares with.</summary>
public interface IPictureShare
{
    /// <summary>False when this device can't share pictures; the page then offers a download.</summary>
    Task<bool> ShareAsync(byte[] picture, string fileName, string title);
}

/// <summary>A ride's picture as drawn by wwwroot/js/ride-picture.js; its bytes stay there until needed.</summary>
/// <param name="Mapped">False when the map couldn't be loaded, or wasn't asked for.</param>
public sealed record RidePicture(string Key, string PreviewUrl, bool Mapped);

/// <summary>What the rider wants on their pictures; kept on the phone for the next one.</summary>
/// <param name="Mine">Top speed, smoothness and g-force: otherwise nobody but the rider sees them.</param>
public sealed record PictureChoices(bool Map = true, bool Mine = true);

/// <summary>Draws a ride's picture in the browser and shares it, saves it, or gets it ready for the club's gallery.</summary>
public sealed class RidePictures(IJSRuntime js, IOptions<LiveMapOptions> options, IServiceProvider services)
{
    private readonly LiveMapOptions _map = options.Value;
    private readonly IPictureShare? _phone = (IPictureShare?)services.GetService(typeof(IPictureShare));
    private IJSObjectReference? _module;

    /// <summary>What the rider chose to show, and always the track without its ends.</summary>
    /// <param name="rider">The line under the ride's name: who rode, and on what.</param>
    public async Task<RidePicture?> DrawAsync(DayRide ride, string? geometry, string? rider, PictureChoices show)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<RidePicture?>("draw", new
            {
                Track = RideLine.WithoutEnds(geometry),
                ride.Name,
                Rider = rider,
                Date = $"{RideText.Date(ride.StartedAt)}, {Clock(ride.StartedAt)} – {Clock(ride.EndedAt)}",
                Km = RideText.Km(ride.Km),
                Numbers = Numbers(ride, show.Mine),
                Map = show.Map ? new { _map.TileUrl, _map.Attribution, _map.MaxZoom } : null
            });
        }
        catch (JSException) { return null; }
    }

    private static string Clock(DateTimeOffset at) => at.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Up to nine, the most telling first. What says nothing (0 m climbed on the plains) makes room for the next.</summary>
    public static string[][] Numbers(DayRide ride, bool mine)
    {
        var all = new List<string[]>
        {
            new[] { "Riding time", RideText.Time(TimeSpan.FromMinutes(ride.MovingMinutes)) },
            new[] { "Average", $"{ride.AverageKmh.ToString("0", CultureInfo.InvariantCulture)} km/h" }
        };
        if (mine && ride.TopSpeedKmh is { } fast)
        {
            all.Add(["Top speed", $"{fast} km/h"]);
            if (ride.Smoothness is { } smooth) all.Add(["Smoothness", $"{smooth} / 100"]);
        }
        if (ride.ClimbMetres > 0) all.Add(["Climbed", $"{RideText.Number(ride.ClimbMetres)} m"]);
        if (ride.HighestMetres is >= 300 and { } top) all.Add(["Highest point", $"{RideText.Number(top)} m"]);
        if (mine && ride.TopSpeedKmh is not null)
            all.AddRange([["Hardest braking", RideText.G(ride.Braking)], ["Hardest cornering", RideText.G(ride.Cornering)], ["Hardest pull-away", RideText.G(ride.Pull)]]);
        if (ride.NewPlaces > 0) all.Add(["New places", RideText.Number(ride.NewPlaces)]);
        if (ride.Stops > 0) all.Add(["Stops", RideText.Number(ride.Stops)]);
        if (ride.EndedAt - ride.StartedAt is var whole && whole.TotalMinutes >= ride.MovingMinutes + 2) all.Add(["Total time", RideText.Time(whole)]);
        return [.. all.Take(9)];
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
