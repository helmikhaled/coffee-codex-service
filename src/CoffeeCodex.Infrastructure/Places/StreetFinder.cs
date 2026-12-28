using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CoffeeCodex.Application.Places;

namespace CoffeeCodex.Infrastructure.Places;

/// <summary>Asks OpenStreetMap which street a position is on, and where a street or building is. Its free service allows one question a second.</summary>
internal sealed partial class StreetFinder(HttpClient http, StreetQueue queue)
{
    /// <summary>The middle of a longer street says too little about where a cafe on it is.</summary>
    private const double MaxStreetKm = 2;

    /// <summary>"13 Jalan Barat, Off, Jln Imbi" has two.</summary>
    private const int MaxStreets = 2;

    /// <summary>Someone may be waiting, a second for each.</summary>
    private const int MaxBuildings = 2;

    private static readonly HashSet<string> Towns =
        [.. StartingLists.Areas.Select(area => SearchText.From(area.Name)), "selangor", "malaysia", "wilayah persekutuan", "bangi", "damansara", "sunway"];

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

    /// <summary>
    /// The middle of the street in the address, or else of the building in the name or address. At most 1 km from any end of it.
    /// Null when the map has neither by exactly that name, or gives no quick answer.
    /// </summary>
    public async Task<(double Latitude, double Longitude)?> FindMiddleAsync(
        string name,
        string? address,
        string areaSlug,
        CancellationToken cancellationToken) =>
        (await LookUpAsync(name, address, areaSlug, cancellationToken)).Middle;

    /// <summary>The same, and what came of each name.</summary>
    public async Task<StreetLookUp> LookUpAsync(string name, string? address, string areaSlug, CancellationToken cancellationToken)
    {
        var (unknown, tooLong, hasAnswer) = (new List<string>(), new List<string>(), true);
        if (StartingLists.FindArea(areaSlug) is not { } area)
        {
            return new StreetLookUp(null, null, unknown, tooLong, hasAnswer);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var wanted = Streets(address).Take(MaxStreets).Select(street => (Field: "street", Name: street))
                .Concat(Buildings(name, address).Take(MaxBuildings).Select(building => (Field: "q", Name: building)));
            foreach (var (field, text) in wanted)
            {
                if (await FindBoxesAsync(field, text, area, limit.Token) is not { } boxes)
                {
                    hasAnswer = false;
                }
                else if (boxes.Count == 0)
                {
                    unknown.Add(text);
                }
                else if (FindMiddle(boxes) is { } middle)
                {
                    return new StreetLookUp(middle, text, unknown, tooLong, hasAnswer);
                }
                else
                {
                    tooLong.Add(text);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Took too long, which is no reason to keep the person waiting.
            hasAnswer = false;
        }

        return new StreetLookUp(null, null, unknown, tooLong, hasAnswer);
    }

    /// <summary>South, north, west and east of each part with that name. Null when the map does not answer.</summary>
    private async Task<List<double[]>?> FindBoxesAsync(
        string field,
        string wanted,
        StartingLists.AreaItem area,
        CancellationToken cancellationToken)
    {
        var found = await AskAsync<List<MapItem>>(
            string.Create(
                CultureInfo.InvariantCulture,
                $"search?format=jsonv2&countrycodes=my&limit=20&namedetails=1&bounded=1&{field}={Uri.EscapeDataString(wanted)}&viewbox={area.Longitude - AreaDegrees},{area.Latitude + AreaDegrees},{area.Longitude + AreaDegrees},{area.Latitude - AreaDegrees}"),
            cancellationToken);
        var text = SearchText.From(wanted);
        return found?
            .Where(item => field == "street" ? item.Category == "highway" : item.Category is not ("highway" or "place" or "boundary"))
            .Where(item => item.Box is { Length: 4 } && item.HasName(text))
            .Select(item => Array.ConvertAll(item.Box!, side => double.Parse(side, CultureInfo.InvariantCulture)))
            .ToList();
    }

    private static (double Latitude, double Longitude)? FindMiddle(List<double[]> boxes)
    {
        var (south, north, west, east) = (boxes.Min(box => box[0]), boxes.Max(box => box[1]), boxes.Min(box => box[2]), boxes.Max(box => box[3]));
        return MapPlace.DistanceKm(south, west, north, east) <= MaxStreetKm ? ((south + north) / 2, (west + east) / 2) : null;
    }

    /// <summary>
    /// "W Cafe @ Ara Damansara Medical Centre" gives "Ara Damansara Medical Centre", and "Unit 63-3, 3rd Floor, The Highway Centre,
    /// Jalan Kilang, 46050 Petaling Jaya" gives "The Highway Centre".
    /// </summary>
    private static IEnumerable<string> Buildings(string name, string? address) =>
        name.Split('@').Skip(1)
            .Concat((address ?? string.Empty).Split(','))
            .Select(part => part.Trim())
            .Where(part => part.Count(char.IsLetter) >= 3 && !NotABuilding().IsMatch(part) && !StreetName().IsMatch(part))
            .Where(part => !Towns.Contains(SearchText.From(part)))
            .DistinctBy(part => SearchText.From(part));

    /// <summary>
    /// "2, Jln Galloway, 50150 Kuala Lumpur" gives "Jalan Galloway", and "13 Arked Esplanad" after a street gives only the "13".
    /// </summary>
    private static IEnumerable<string> Streets(string? address) =>
        StreetName().Matches(address ?? string.Empty)
            .Select(match => ShortForStreet().Replace(match.Value.Trim(), "Jalan "))
            .Select(street => ShortForLane().Replace(street, "Lorong "))
            .Select(street => AsOnTheMap(TextAfterNumber().Replace(street, "$1")))
            .DistinctBy(street => SearchText.From(street));

    /// <summary>
    /// The map finds nothing when a space is missing or too many: it has "Jalan SS 21/58" for "Jalan SS21/58", and
    /// "Jalan Plumbum U7/U" for "Jalan Plumbum U 7/U".
    /// </summary>
    private static string AsOnTheMap(string street) =>
        LetterAndSpace().Replace(SectionWithoutSpace().Replace(street, "$1 "), "$1");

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

    [GeneratedRegex(@"\b(jalan|jln\.?|lorong|lrg\.?|persiaran|lebuh|lebuhraya|lingkaran|changkat|medan)\s+((?!\b[0-9]{5}\b)[^,，])+", RegexOptions.IgnoreCase)]
    private static partial Regex StreetName();

    [GeneratedRegex(@"\b(ss|pjs|pju|usj|bu|bk)(?=[0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex SectionWithoutSpace();

    /// <summary>Streets in Shah Alam have the number of their section: "U 7/U", and also "A 9/A".</summary>
    [GeneratedRegex(@"\b([a-z])\s+(?=[0-9]+/[a-z0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex LetterAndSpace();

    [GeneratedRegex(@"^(.*?[0-9][a-z0-9/]*)\s+[a-z]{3,}\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex TextAfterNumber();

    /// <summary>Units, floors, postcodes, sections of a town, and councils.</summary>
    [GeneratedRegex(@"\b(unit|lot|block|blok|level|floor|tingkat|seksyen|section|council|majlis|taman)\b|\b[0-9]{5}\b|^(ss|pjs|pju|usj)\s*[0-9]+$|^[a-z]{0,3}[0-9]*(-[a-z0-9]+)+$", RegexOptions.IgnoreCase)]
    private static partial Regex NotABuilding();

    [GeneratedRegex(@"^jln\.?\s+", RegexOptions.IgnoreCase)]
    private static partial Regex ShortForStreet();

    [GeneratedRegex(@"^lrg\.?\s+", RegexOptions.IgnoreCase)]
    private static partial Regex ShortForLane();

    private sealed record Answer([property: JsonPropertyName("address")] Parts? Address);

    private sealed record Parts(
        [property: JsonPropertyName("road")] string? Road,
        [property: JsonPropertyName("postcode")] string? Postcode,
        [property: JsonPropertyName("city")] string? City,
        [property: JsonPropertyName("town")] string? Town);

    /// <summary>A building, or a part of a street. The map cuts streets where they change, such as to one-way.</summary>
    private sealed record MapItem(
        [property: JsonPropertyName("category")] string? Category,
        [property: JsonPropertyName("boundingbox")] string[]? Box,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("namedetails")] Dictionary<string, string>? OtherNames)
    {
        /// <summary>The map also answers with what is spelled alike, such as the next street. "A Place Where - APW" is also "APW".</summary>
        public bool HasName(string text) => (OtherNames?.Values ?? Enumerable.Empty<string>())
            .Append(Name ?? string.Empty)
            .SelectMany(name => name.Split(" - ").Append(name))
            .Any(name => SearchText.From(AsOnTheMap(name)) == text);
    }
}

/// <param name="Middle">Null when nothing was found.</param>
/// <param name="Name">Of the street or building that was found.</param>
/// <param name="Unknown">Names that the map does not have in the area.</param>
/// <param name="TooLong">Streets that are on the map, but too long for their middle to say much.</param>
/// <param name="HasAnswer">False when the map did not answer every question.</param>
internal sealed record StreetLookUp(
    (double Latitude, double Longitude)? Middle,
    string? Name,
    IReadOnlyList<string> Unknown,
    IReadOnlyList<string> TooLong,
    bool HasAnswer);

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
