using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Places;

/// <summary>For places that were added without a position, such as when the map did not answer. Runs every night.</summary>
internal sealed class StreetPositions(Catalogue catalogue, StreetFinder streets)
{
    /// <param name="save">False only tells what it would do.</param>
    /// <param name="limit">Any places, so that those the map does not know never keep the others waiting.</param>
    /// <returns>A line for each place.</returns>
    public async Task<IReadOnlyList<string>> FindAsync(bool save, CancellationToken cancellationToken, int limit = int.MaxValue)
    {
        var lines = new List<string>();
        var found = 0;
        var places = (await catalogue.Places.RefreshAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(place => place.Latitude is null && place.Status is (PlaceStatus.Active or PlaceStatus.Pending))
            .OrderBy(_ => Random.Shared.Next())
            .Take(limit)
            .OrderBy(place => place.Name, StringComparer.InvariantCultureIgnoreCase)
            .ToList();
        foreach (var place in places)
        {
            var position = await streets.FindMiddleAsync(place.Name, place.Address, place.AreaSlug, cancellationToken);
            if (position is var (latitude, longitude))
            {
                found++;
                if (save)
                {
                    await catalogue.ChangePlaceAsync(place.Id, saved => Task.FromResult(TrySet(saved, latitude, longitude)), cancellationToken);
                }
            }

            lines.Add(FormattableString.Invariant(
                $"{place.Name} | {place.AreaSlug} | {place.Address ?? "no address"} | {(position is null ? "not found" : $"{position.Value.Latitude:F5},{position.Value.Longitude:F5}")}"));
        }

        lines.Add($"{(save ? "Saved" : "Found, not saved:")} {found} of {places.Count}.");
        return lines;
    }

    private static bool TrySet(Place place, double latitude, double longitude)
    {
        if (place.Latitude is not null)
        {
            return false;
        }

        (place.Latitude, place.Longitude, place.IsStreetPosition) = (latitude, longitude, true);
        return true;
    }
}
