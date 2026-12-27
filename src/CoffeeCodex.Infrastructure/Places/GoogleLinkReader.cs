using CoffeeCodex.Application;
using CoffeeCodex.Application.Places;

namespace CoffeeCodex.Infrastructure.Places;

/// <summary>Follows Google's short links one checked step at a time, up to the address that names the place.</summary>
/// <param name="http">Must not follow redirects by itself.</param>
internal sealed class GoogleLinkReader(HttpClient http, StreetFinder streets) : IPlaceLinkReader
{
    private const int MaxSteps = 4;

    public async Task<PlaceFromLink> ReadAsync(string? sharedText, CancellationToken cancellationToken)
    {
        var link = GoogleLink.Find(sharedText);
        try
        {
            for (var step = 0; step < MaxSteps && link is not null && GoogleLink.IsShort(link); step++)
            {
                using var response = await http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                link = response.Headers.Location is { } next ? new Uri(link, next) : null;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or UriFormatException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            link = null;
        }

        if (link is null || GoogleLink.Read(link) is not { } place)
        {
            throw new RefusedException(RefusalReason.Invalid, "That is not a Google link to a place, or it could not be read.");
        }

        return place.Address is null && GoogleLink.Position(link) is var (latitude, longitude)
            ? place with { Address = await streets.FindAsync(latitude, longitude, cancellationToken) }
            : place;
    }
}
