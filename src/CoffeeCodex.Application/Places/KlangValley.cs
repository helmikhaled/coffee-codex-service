using System.Globalization;
using System.Text.RegularExpressions;

namespace CoffeeCodex.Application.Places;

/// <summary>Where the site is for now.</summary>
public static partial class KlangValley
{
    /// <summary>Whether the position or the postcode is of somewhere else. The position counts more. Without either, nobody knows.</summary>
    public static bool IsOutside(double? latitude, double? longitude, string? address) =>
        latitude is { } north && longitude is { } east
            ? MapPlace.NearestArea(north, east) is null
            : Postcode().Matches(address ?? string.Empty) is { Count: > 0 } postcodes && !postcodes.Any(found => IsPostcode(found.Value));

    /// <summary>Selangor, Kuala Lumpur, Putrajaya, Cyberjaya, the airport, and the north east from Ampang to Batu Caves.</summary>
    private static bool IsPostcode(string postcode) =>
        int.Parse(postcode.AsSpan(0, 2), CultureInfo.InvariantCulture) is (>= 40 and <= 48) or (>= 50 and <= 60) or (>= 62 and <= 64) or 68;

    [GeneratedRegex(@"\b[0-9]{5}\b")]
    private static partial Regex Postcode();
}
