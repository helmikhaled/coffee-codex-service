using System.Text.Json;
using Azure.Data.Tables;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Places;

internal sealed class PlaceImporter(
    Catalogue catalogue,
    TableStorage storage,
    HttpClient httpClient,
    TimeProvider timeProvider) : IPlaceImporter
{
    /// <summary>Klang Valley: cafes, coffee shops, and eateries that are kopitiams or mamaks.</summary>
    private const string OverpassQuery =
        """
        [out:json][timeout:50][bbox:2.75,101.30,3.40,101.95];
        (
          nw["amenity"="cafe"]["name"];
          nw["shop"="coffee"]["name"];
          nw["amenity"~"^(restaurant|fast_food|food_court)$"]["cuisine"~"coffee_shop|kopitiam|mamak",i]["name"];
          nw["amenity"~"^(restaurant|fast_food|food_court)$"]["name"~"kopitiam|kedai kopi|restoran kopi|coffee|mamak|茶餐室|茶室",i];
        );
        out center tags;
        """;

    public async Task<PlaceImportResult> ImportFromMapAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var content = new FormUrlEncodedContent([new("data", OverpassQuery)]);
            using var response = await httpClient.PostAsync("https://overpass-api.de/api/interpreter", content, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await ImportAsync(body, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new MapDataException("OpenStreetMap's server did not answer. Try again in a few minutes.", exception);
        }
    }

    public async Task<PlaceImportResult> ImportAsync(Stream overpassJson, CancellationToken cancellationToken)
    {
        MapAnswer? answer;
        try
        {
            answer = await JsonSerializer.DeserializeAsync<MapAnswer>(overpassJson, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new MapDataException("The map data could not be read.", exception);
        }

        // Overpass reports a timeout as a success, with partial results and a remark.
        if (answer?.Elements is not { Count: > 0 } elements || answer.Remark is not null)
        {
            throw new MapDataException($"The map data is incomplete. {answer?.Remark}".Trim());
        }

        var incoming = elements.Select(MapPlace.From).OfType<MapPlace>().DistinctBy(place => place.OsmId).ToList();
        var (added, updated, saved) = (0, 0, new HashSet<string>());
        await TableStorage.RetryAsync(
            async () =>
            {
                var guard = await catalogue.GuardAsync(Catalogue.PlacePartition, cancellationToken);
                var rows = await catalogue.Places.RefreshAsync(cancellationToken);
                saved.UnionWith(rows.Values.Select(row => row.Value.OsmId).OfType<string>());
                foreach (var batch in FindChanges(incoming, rows.Values).Chunk(TableStorage.MaxChanges - 1))
                {
                    var versions = await storage.SaveAsync(Tables.Catalogue, Catalogue.PlacePartition, [guard, .. batch], cancellationToken);
                    guard = Catalogue.GuardAfter(versions[0]);
                    added += batch.Count(change => change.Type == TableTransactionActionType.Add);
                    updated += batch.Count(change => change.Type != TableTransactionActionType.Add);
                }

                await catalogue.Places.RefreshAsync(cancellationToken);
                return true;
            },
            cancellationToken);

        var current = incoming.Select(place => place.OsmId).ToHashSet();
        return new PlaceImportResult(
            added,
            updated,
            elements.Count - incoming.Count,
            saved.Count(osmId => !current.Contains(osmId)));
    }

    private List<Change> FindChanges(List<MapPlace> incoming, IEnumerable<Row<Place>> rows)
    {
        var known = rows.ToList();
        var saved = known.Where(row => row.Value.OsmId is not null).ToDictionary(row => row.Value.OsmId!);
        var takenSlugs = known.Select(row => row.Value.Slug).ToHashSet();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var changes = new List<Change>();
        foreach (var source in incoming)
        {
            if (!saved.TryGetValue(source.OsmId, out var row))
            {
                var place = new Place
                {
                    Id = Guid.CreateVersion7(),
                    OsmId = source.OsmId,
                    Slug = NewSlug(source, takenSlugs),
                    Status = PlaceStatus.Active,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                Apply(source, place);
                changes.Add(Change.Add(Catalogue.Key(place.Id), place));
                continue;
            }

            if (row.Value.ClaimedByProfileId is not null)
            {
                continue; // The owner looks after these details.
            }

            var changed = TableStorage.Copy(row.Value);
            Apply(source, changed);
            if (TableStorage.ToJson(changed) != TableStorage.ToJson(row.Value))
            {
                changed.UpdatedAt = now;
                changes.Add(Change.Update(row.Key, changed, row.ETag));
            }
        }

        return changes;
    }

    /// <summary>The page address and the status stay as they are on a repeat import.</summary>
    private static void Apply(MapPlace source, Place place)
    {
        place.Name = source.Name;
        place.Aliases = source.Aliases;
        place.SearchText = source.SearchText;
        place.Kind = source.Kind;
        place.AreaSlug = source.AreaSlug;
        place.ChainSlug = source.ChainSlug;
        place.Address = source.Address;
        place.Latitude = source.Latitude;
        place.Longitude = source.Longitude;
        place.HoursText = source.HoursText;
    }

    public async Task<OpenPlacesDto> ExportAsync(CancellationToken cancellationToken) => new(
        "© OpenStreetMap contributors",
        "Open Database License 1.0, https://opendatacommons.org/licenses/odbl/1-0/",
        (await catalogue.Places.GetAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(place => place.Status == PlaceStatus.Active)
            .OrderBy(place => place.Name, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(place => place.Id)
            .Select(place => new OpenPlaceDto(
                place.OsmId,
                place.Name,
                place.Kind,
                StartingLists.AreaName(place.AreaSlug),
                place.Address,
                place.IsStreetPosition || place.IsTypedPosition ? null : place.Latitude,
                place.IsStreetPosition || place.IsTypedPosition ? null : place.Longitude,
                place.HoursText))
            .ToList());

    private static string NewSlug(MapPlace place, HashSet<string> taken)
    {
        var name = SearchText.Slug(place.Name);
        var slug = $"{(name.Length > 0 ? name : "cafe")}-{place.AreaSlug}";
        if (!taken.Add(slug))
        {
            slug = $"{slug}-{place.OsmId[0]}{place.OsmId.Split('/')[1]}";
            taken.Add(slug);
        }

        return slug;
    }
}
