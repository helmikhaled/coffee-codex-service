using System.Text.RegularExpressions;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Places;

/// <summary>Tells whether a place that someone adds is one that is already listed.</summary>
/// <param name="Name">As typed.</param>
public sealed partial record SamePlace(string Name, string AreaSlug, string? Address, double? Latitude, double? Longitude)
{
    /// <summary>A phone's position can be off by a street.</summary>
    private const double SameMetres = 150;

    private readonly string _name = NameWithoutArea(Name, AreaSlug);
    private readonly string? _street = Street(Address);
    private readonly bool _isChain = MapPlace.KindOf(Name) == PlaceKind.ChainOutlet;

    /// <summary>Only places with the same key can be the same.</summary>
    public string NameKey => _name;

    /// <summary>Whether the names are the same, without the area that people add to the end.</summary>
    public bool HasNameOf(Place place) => _name == NameWithoutArea(place.Name, place.AreaSlug);

    public bool Is(Place place)
    {
        if (!HasNameOf(place))
        {
            return false;
        }

        if (Latitude is { } latitude && Longitude is { } longitude && place is { IsStreetPosition: false, Latitude: { } otherLatitude, Longitude: { } otherLongitude })
        {
            return MapPlace.DistanceKm(latitude, longitude, otherLatitude, otherLongitude) * 1000 <= SameMetres;
        }

        if (_street is not null && Street(place.Address) is { } otherStreet)
        {
            return _street == otherStreet;
        }

        // Nothing to tell them apart. Only chains often have several in one area.
        return !_isChain && AreaSlug == place.AreaSlug;
    }

    private static string NameWithoutArea(string name, string areaSlug)
    {
        var text = SearchText.From(name);
        var area = SearchText.From(StartingLists.AreaName(areaSlug));
        return area.Length > 0 && text.EndsWith($" {area}", StringComparison.Ordinal) ? text[..^(area.Length + 1)] : text;
    }

    /// <summary>"No. 49, Jln Telawi 3, 59100" becomes "jalan telawi 3".</summary>
    private static string? Street(string? address)
    {
        var match = StreetName().Match(string.Join(" , ", (address ?? string.Empty).Split(',').Select(part => SearchText.From(part))));
        return match.Success ? match.Value.Trim().Replace("jln ", "jalan ", StringComparison.Ordinal) : null;
    }

    [GeneratedRegex(@"\b(jalan|jln|lorong|persiaran|lebuh|lebuhraya|lingkaran|changkat|medan|plaza|dataran) [^,]+")]
    private static partial Regex StreetName();
}
