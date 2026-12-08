using BBG.Rides.Application.Abstractions;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Asks Photon and Nominatim together and merges their answers: Photon is better at partial and misspelt names,
/// Nominatim at full addresses. Naming a tapped point stays with Nominatim.
/// </summary>
internal sealed class CombinedPlaceDirectory(PhotonPlaceDirectory photon, NominatimPlaceDirectory nominatim) : IPlaceDirectory
{
    public const int MaxResults = 8;

    public async Task<IReadOnlyList<PlaceDto>> SearchAsync(string text, double? nearLatitude, double? nearLongitude, CancellationToken cancellationToken)
    {
        var fromPhoton = photon.SearchAsync(text, nearLatitude, nearLongitude, cancellationToken);
        var fromNominatim = nominatim.SearchAsync(text, nearLatitude, nearLongitude, cancellationToken);
        return Merge(await fromPhoton, await fromNominatim);
    }

    public Task<PlaceDto?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken) =>
        nominatim.ReverseAsync(latitude, longitude, cancellationToken);

    /// <summary>Takes from each list in turn (each is best-first), dropping a place already listed by the other.</summary>
    internal static IReadOnlyList<PlaceDto> Merge(IReadOnlyList<PlaceDto> first, IReadOnlyList<PlaceDto> second)
    {
        var merged = new List<PlaceDto>(MaxResults);
        for (var i = 0; merged.Count < MaxResults && (i < first.Count || i < second.Count); i++)
        {
            foreach (var list in new[] { first, second })
            {
                if (i < list.Count && merged.Count < MaxResults && !merged.Any(m => Same(m, list[i]))) merged.Add(list[i]);
            }
        }
        return merged;
    }

    // The same place: within 50 m, or the same name within 500 m (the two directories pin buildings differently).
    private static bool Same(PlaceDto a, PlaceDto b)
    {
        var metres = DistanceMetres(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
        return metres < 50 || (metres < 500 && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static double DistanceMetres(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6_371_000;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
