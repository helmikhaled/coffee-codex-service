using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Places;

public sealed record MapAnswer(
    [property: JsonPropertyName("elements")] IReadOnlyList<MapElement>? Elements,
    [property: JsonPropertyName("remark")] string? Remark);

public sealed record MapPosition(
    [property: JsonPropertyName("lat")] double Latitude,
    [property: JsonPropertyName("lon")] double Longitude);

public sealed record MapElement(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("lat")] double? Latitude,
    [property: JsonPropertyName("lon")] double? Longitude,
    [property: JsonPropertyName("center")] MapPosition? Center,
    [property: JsonPropertyName("tags")] IReadOnlyDictionary<string, string>? Tags);

/// <summary>What Coffee Codex keeps from one OpenStreetMap entry.</summary>
public sealed partial record MapPlace(
    string OsmId,
    string Name,
    List<string> Aliases,
    string SearchText,
    PlaceKind Kind,
    string AreaSlug,
    string? ChainSlug,
    string? Address,
    double Latitude,
    double Longitude,
    string? HoursText)
{
    public const double MaxAreaDistanceKm = 9;

    /// <summary>One degree north, and here nearly one degree east.</summary>
    public const double DegreeKm = 111.2;

    private static readonly string[] OtherNameKeys = ["name:en", "name:ms", "name:zh", "alt_name", "old_name"];

    /// <summary>Null when it has no name or position, or is outside Klang Valley.</summary>
    public static MapPlace? From(MapElement element)
    {
        string? Tag(string key) => element.Tags?.GetValueOrDefault(key)?.Trim() is { Length: > 0 } value ? value : null;

        var name = Tag("name");
        var latitude = element.Latitude ?? element.Center?.Latitude;
        var longitude = element.Longitude ?? element.Center?.Longitude;
        if (name is null || latitude is null || longitude is null
            || NearestArea(latitude.Value, longitude.Value) is not { } area)
        {
            return null;
        }

        var searchName = Places.SearchText.From(name);
        var chain = FindChain(searchName) ?? FindChain(Places.SearchText.From(Tag("brand")));
        var aliases = OtherNameKeys
            .SelectMany(key => Tag(key)?.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [])
            .Where(alias => alias != name)
            .Distinct()
            .ToList();
        var street = JoinPresent(Tag("addr:housenumber"), Tag("addr:street"));

        return new MapPlace(
            $"{element.Type}/{element.Id}",
            Shorten(name, 200)!,
            aliases,
            Places.SearchText.From([name, .. aliases, chain?.Name]),
            KindOf(searchName, Tag("cuisine") ?? string.Empty, chain is not null),
            area.Slug,
            chain?.Slug,
            Shorten(JoinPresent(street, Tag("addr:postcode"), Tag("addr:city")), 500),
            latitude.Value,
            longitude.Value,
            Shorten(Tag("opening_hours"), 500));
    }

    /// <summary>The area whose centre is closest, or null outside Klang Valley.</summary>
    public static StartingLists.AreaItem? NearestArea(double latitude, double longitude)
    {
        var nearest = StartingLists.Areas.MinBy(area => DistanceKm(area.Latitude, area.Longitude, latitude, longitude))!;
        return DistanceKm(nearest.Latitude, nearest.Longitude, latitude, longitude) <= MaxAreaDistanceKm ? nearest : null;
    }

    public static double DistanceKm(double fromLatitude, double fromLongitude, double latitude, double longitude)
    {
        var east = (fromLongitude - longitude) * Math.Cos(latitude * Math.PI / 180);
        return Math.Sqrt((east * east) + Math.Pow(fromLatitude - latitude, 2)) * DegreeKm;
    }

    private static StartingLists.ChainItem? FindChain(string searchName) =>
        StartingLists.Chains.FirstOrDefault(chain => chain.NameStarts.Any(start =>
            searchName == start || searchName.StartsWith(start + " ", StringComparison.Ordinal)));

    /// <summary>The likely type, from the name alone.</summary>
    public static PlaceKind KindOf(string name)
    {
        var searchName = Places.SearchText.From(name);
        return KindOf(searchName, string.Empty, FindChain(searchName) is not null);
    }

    private static PlaceKind KindOf(string searchName, string cuisine, bool isChain)
    {
        bool Serves(string type) => cuisine.Contains(type, StringComparison.OrdinalIgnoreCase);

        return isChain ? PlaceKind.ChainOutlet
            : Mamak().IsMatch(searchName) || Serves("mamak") ? PlaceKind.Mamak
            : Kopitiam().IsMatch(searchName) || Serves("kopitiam") ? PlaceKind.Kopitiam
            : Specialty().IsMatch(searchName) ? PlaceKind.Specialty
            : PlaceKind.Other;
    }

    private static string? JoinPresent(params string?[] parts) =>
        string.Join(", ", parts.Where(part => part is not null)) is { Length: > 0 } joined ? joined : null;

    private static string? Shorten(string? text, int length) => text?.Length > length ? text[..length] : text;

    [GeneratedRegex(@"\bmamak\b")]
    private static partial Regex Mamak();

    [GeneratedRegex("kopitiam|kedai kopi|restoran kopi|茶室|茶餐室")]
    private static partial Regex Kopitiam();

    [GeneratedRegex(@"\b(roasters?|roastery|specialty coffee)\b")]
    private static partial Regex Specialty();
}
