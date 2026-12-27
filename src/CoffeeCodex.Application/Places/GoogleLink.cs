using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Places;

/// <param name="Link">As shared, also with text around it.</param>
public sealed record ReadPlaceLinkCommand(string? Link);

/// <summary>A suggestion for the form. Nothing is saved.</summary>
/// <param name="AreaSlug">Null when the link does not tell.</param>
/// <param name="Address">Null when not known.</param>
/// <param name="IsOutside">The link says that it is not in Klang Valley, so it cannot be added.</param>
public sealed record PlaceFromLink(string Name, PlaceKind Kind, string? AreaSlug, string? Address = null, bool IsOutside = false);

public interface IPlaceLinkReader
{
    Task<PlaceFromLink> ReadAsync(string? sharedText, CancellationToken cancellationToken);
}

/// <summary>Reads what the address of a Google link says, never the page behind it.</summary>
public static partial class GoogleLink
{
    private const int MaxLength = 4000;

    private static readonly string[] SearchHosts = ["www.google.com", "google.com", "www.google.com.my", "google.com.my"];

    private static readonly string[] MapsHosts = ["maps.google.com", "maps.google.com.my"];

    /// <summary>The first Google link in the text, always as HTTPS.</summary>
    public static Uri? Find(string? sharedText)
    {
        if (sharedText is null || sharedText.Length > MaxLength)
        {
            return null;
        }

        return Links().Matches(sharedText)
            .Select(match => Uri.TryCreate("https://" + match.Groups["rest"].Value, UriKind.Absolute, out var link) ? link : null)
            .FirstOrDefault(link => link is not null && IsGoogle(link));
    }

    /// <summary>The only addresses that the service may open. All they do is redirect.</summary>
    public static bool IsShort(Uri link) => IsSafe(link) && link.Host switch
    {
        "share.google" or "maps.app.goo.gl" => true,
        "goo.gl" => link.AbsolutePath.StartsWith("/maps/", StringComparison.Ordinal),
        "g.co" => link.AbsolutePath.StartsWith("/kgs/", StringComparison.Ordinal),
        _ => SearchHosts.Contains(link.Host) && link.AbsolutePath == "/share.google",
    };

    /// <summary>Null when the address does not name a place.</summary>
    public static PlaceFromLink? Read(Uri link)
    {
        if (!IsGoogle(link) || IsShort(link))
        {
            return null;
        }

        var text = Text(link)?.Trim();
        var parts = text?.Split(',', 2, StringSplitOptions.TrimEntries);
        var name = parts?[0];
        var searchName = SearchText.From(name);
        if (name is null || name.Length > 200 || !searchName.Any(char.IsLetter) || PositionText().IsMatch(name))
        {
            return null;
        }

        // The Google Maps app puts the address after the name. After a search, a comma can mean anything.
        var address = parts is [_, { Length: > 0 and <= 500 } rest] && link.AbsolutePath != "/search" ? rest : null;
        var pin = Pin(link);
        return KlangValley.IsOutside(pin?.Latitude, pin?.Longitude, address)
            ? new PlaceFromLink(name, MapPlace.KindOf(name), AreaSlug: null, address, IsOutside: true)
            : new PlaceFromLink(name, MapPlace.KindOf(name), (AreaByPosition(link) ?? AreaByName(text!))?.Slug, address);
    }

    /// <summary>Only to suggest the area and street. The position itself is Google's and is not kept.</summary>
    /// <returns>Null without a pin in Klang Valley.</returns>
    public static (double Latitude, double Longitude)? Position(Uri link) =>
        Pin(link) is var (latitude, longitude) && MapPlace.NearestArea(latitude, longitude) is not null ? (latitude, longitude) : null;

    private static (double Latitude, double Longitude)? Pin(Uri link) =>
        PinInPath().Match(link.AbsolutePath) is { Success: true } match
        && double.TryParse(match.Groups["lat"].Value, CultureInfo.InvariantCulture, out var latitude)
        && double.TryParse(match.Groups["lng"].Value, CultureInfo.InvariantCulture, out var longitude)
            ? (latitude, longitude)
            : null;

    private static bool IsGoogle(Uri link) =>
        IsShort(link) || (IsSafe(link) && (SearchHosts.Contains(link.Host) || MapsHosts.Contains(link.Host)));

    private static bool IsSafe(Uri link) =>
        link.Scheme == Uri.UriSchemeHttps && link.IsDefaultPort && link.UserInfo.Length == 0;

    private static string? Text(Uri link)
    {
        var path = link.AbsolutePath;
        if (NameInPath().Match(path) is { Success: true } match)
        {
            return WebUtility.UrlDecode(match.Groups["name"].Value);
        }

        var isSearch = path is "/search" or "/maps" or "/maps/" or "/maps/search/" or "/maps/search"
            || (path == "/" && MapsHosts.Contains(link.Host));
        return isSearch ? Query(link, "query") ?? Query(link, "q") : null;
    }

    private static string? Query(Uri link, string name) => link.Query.TrimStart('?')
        .Split('&')
        .Where(part => part.StartsWith(name + "=", StringComparison.Ordinal))
        .Select(part => WebUtility.UrlDecode(part[(name.Length + 1)..]))
        .FirstOrDefault();

    private static StartingLists.AreaItem? AreaByPosition(Uri link) =>
        Position(link) is var (latitude, longitude) ? MapPlace.NearestArea(latitude, longitude) : null;

    /// <summary>The smallest area named in the text: Bangsar rather than Kuala Lumpur.</summary>
    private static StartingLists.AreaItem? AreaByName(string text)
    {
        var words = $" {StreetName().Replace(SearchText.From(text), " ")} ";
        return StartingLists.Areas
            .Where(area => words.Contains($" {SearchText.From(area.Name)} ", StringComparison.Ordinal))
            .OrderByDescending(area => area.Parent is not null)
            .ThenByDescending(area => area.Name.Length)
            .FirstOrDefault();
    }

    [GeneratedRegex(@"https?://(?<rest>[^\s<>""]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Links();

    [GeneratedRegex("^/maps/(place|search)/(?<name>[^/]+)")]
    private static partial Regex NameInPath();

    [GeneratedRegex(@"!3d(?<lat>-?\d+(\.\d+)?)!4d(?<lng>-?\d+(\.\d+)?)")]
    private static partial Regex PinInPath();

    /// <summary>Such as 3°07'48.1"N, or a plus code such as 4MJ9+5V.</summary>
    [GeneratedRegex(@"^\d+°|^[23456789CFGHJMPQRVWX]{4,8}\+[23456789CFGHJMPQRVWX]{2,3}\b")]
    private static partial Regex PositionText();

    /// <summary>Jalan Klang Lama is not in Klang.</summary>
    [GeneratedRegex(@"\b(jalan|jln|lorong)\s+\S+")]
    private static partial Regex StreetName();
}
