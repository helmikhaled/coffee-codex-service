using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CoffeeCodex.Application.Places;

namespace CoffeeCodex.Infrastructure.Places;

/// <summary>Asks OpenStreetMap which street a position is on, and where a street is. Its free service allows one question a second.</summary>
internal sealed partial class StreetFinder(HttpClient http, StreetQueue queue)
{
    /// <summary>The middle of a longer street says too little about where a cafe on it is.</summary>
    private const double MaxStreetKm = 2;

    /// <summary>As far from the centre of its area as a place can be.</summary>
    private const double AreaDegrees = MapPlace.MaxAreaDistanceKm / MapPlace.DegreeKm;

    /// <summary>Such as "Jalan Telawi 3, 59100, Kuala Lumpur". Null when there is no quick answer.</summary>
    public async Task<string?> FindAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        var answer = await AskAsync<Answer>(
            string.Create(CultureInfo.InvariantCulture, $"reverse?format=jsonv2&zoom=18&accept-language=en&lat={latitude}&lon={longitude}"),
            cancellationToken);

        // No building number: the nearest building can be a neighbour.
        return answer?.Address is { Road.Length: > 0 } found
            ? string.Join(", ", new[] { found.Road, found.Postcode, found.City ?? found.Town }.Where(part => part is not null))
            : null;
    }

    /// <summary>The middle of the street in the address, at most 1 km from any end of it. Null when it is not found.</summary>
    public async Task<(double Latitude, double Longitude)?> FindMiddleAsync(
        string? address,
        string areaSlug,
        CancellationToken cancellationToken)
    {
        if (Street(address) is not { } street || StartingLists.FindArea(areaSlug) is not { } area)
        {
            return null;
        }

        var parts = await AskAsync<List<StreetPart>>(
            string.Create(
                CultureInfo.InvariantCulture,
                $"search?format=jsonv2&countrycodes=my&limit=20&bounded=1&street={Uri.EscapeDataString(street)}&viewbox={area.Longitude - AreaDegrees},{area.Latitude + AreaDegrees},{area.Longitude + AreaDegrees},{area.Latitude - AreaDegrees}"),
            cancellationToken);

        // Four numbers: south, north, west and east.
        var boxes = parts?
            .Where(part => part.Category == "highway" && part.Box is { Length: 4 })
            .Select(part => Array.ConvertAll(part.Box!, side => double.Parse(side, CultureInfo.InvariantCulture)))
            .ToList();
        if (boxes is not { Count: > 0 })
        {
            return null;
        }

        var (south, north, west, east) = (boxes.Min(box => box[0]), boxes.Max(box => box[1]), boxes.Min(box => box[2]), boxes.Max(box => box[3]));
        return MapPlace.DistanceKm(south, west, north, east) <= MaxStreetKm ? ((south + north) / 2, (west + east) / 2) : null;
    }

    /// <summary>"2, Jln Galloway, 50150 Kuala Lumpur" gives "Jalan Galloway".</summary>
    private static string? Street(string? address) =>
        StreetName().Match(address ?? string.Empty) is { Success: true } match
            ? ShortForStreet().Replace(match.Value.Trim(), "Jalan ")
            : null;

    private async Task<T?> AskAsync<T>(string question, CancellationToken cancellationToken)
        where T : class
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            return await queue.InTurnAsync(
                () => http.GetFromJsonAsync<T>($"https://nominatim.openstreetmap.org/{question}", limit.Token),
                limit.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    [GeneratedRegex(@"\b(jalan|jln\.?|lorong|persiaran|lebuh|lebuhraya|lingkaran|changkat|medan)\s+((?!\b[0-9]{5}\b)[^,])+", RegexOptions.IgnoreCase)]
    private static partial Regex StreetName();

    [GeneratedRegex(@"^jln\.?\s+", RegexOptions.IgnoreCase)]
    private static partial Regex ShortForStreet();

    private sealed record Answer([property: JsonPropertyName("address")] Parts? Address);

    private sealed record Parts(
        [property: JsonPropertyName("road")] string? Road,
        [property: JsonPropertyName("postcode")] string? Postcode,
        [property: JsonPropertyName("city")] string? City,
        [property: JsonPropertyName("town")] string? Town);

    /// <summary>The map cuts a street into parts, for example where it becomes one-way.</summary>
    private sealed record StreetPart(
        [property: JsonPropertyName("category")] string? Category,
        [property: JsonPropertyName("boundingbox")] string[]? Box);
}

/// <summary>One question at a time, and at most one a second.</summary>
internal sealed class StreetQueue(TimeProvider clock)
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private long? _lastAt;

    public async Task<T> InTurnAsync<T>(Func<Task<T>> ask, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken);
        try
        {
            if (_lastAt is { } last && Pause - clock.GetElapsedTime(last) is { Ticks: > 0 } wait)
            {
                await Task.Delay(wait, clock, cancellationToken);
            }

            _lastAt = clock.GetTimestamp();
            return await ask();
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
