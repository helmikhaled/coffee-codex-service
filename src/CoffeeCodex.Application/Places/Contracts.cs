using CoffeeCodex.Application.Recipes.Queries.GetRecipes;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Places;

public sealed record AreaDto(string Slug, string Name);

public sealed record PlaceSummaryDto(
    Guid Id,
    string Slug,
    string Name,
    IReadOnlyList<string> Aliases,
    PlaceKind Kind,
    string Area,
    string? Address,
    double? Latitude,
    double? Longitude,
    bool IsPending)
{
    /// <summary>What members usually pay here, the most reported drinks first.</summary>
    public IReadOnlyList<UsualPrice> Prices { get; init; } = [];

    public static PlaceSummaryDto From(Place place) => new(
        place.Id,
        place.Slug,
        place.Name,
        place.Aliases,
        place.Kind,
        StartingLists.AreaName(place.AreaSlug),
        place.Address,
        place.Latitude,
        place.Longitude,
        place.Status == PlaceStatus.Pending)
    {
        Prices = place.Prices,
    };
}

/// <param name="Text">With none, lists the places in the area (or everywhere).</param>
/// <param name="IncludePending">Also places that members added and nobody else has confirmed.</param>
public sealed record CatalogQuery(
    string? Text,
    string? Area = null,
    bool IncludePending = false);

public sealed record DrinkSummaryDto(Guid Id, string Slug, string Name)
{
    public static DrinkSummaryDto From(Drink drink) => new(drink.Id, drink.Slug, drink.Name);
}

/// <summary>A drink to find a cafe for. With neither area nor position, cafes anywhere.</summary>
public sealed record DrinkPlacesQuery(string? Area, double? Latitude, double? Longitude);

/// <param name="DrinkRating">Members' rating of this drink there, or null below 3 people.</param>
/// <param name="LastHadAt">The last cup of it there that is not private.</param>
/// <param name="HadBy">How many people had it there, without private cups.</param>
/// <param name="SaidYes">How many people say that the cafe serves it.</param>
/// <param name="MenuCheckedAt">When a moderator last saw it on the menu, or null when it is not on a menu that we know.</param>
public sealed record DrinkPlaceDto(
    PlaceSummaryDto Place,
    decimal? DrinkRating,
    int DrinkRaters,
    double? DistanceKm,
    DateTime? LastHadAt,
    int HadBy,
    int SaidYes,
    DateTime? MenuCheckedAt);

public sealed record DrinkPlacesDto(
    DrinkSummaryDto Drink,
    IReadOnlyList<DrinkPlaceDto> Places,
    IReadOnlyList<RecipeSummaryDto> Recipes)
{
    /// <summary>Cafes that may serve it. We know nothing yet, so people who have been there are asked.</summary>
    public IReadOnlyList<PlaceSummaryDto> Ask { get; init; } = [];

    /// <summary>What the drink is, in a few words.</summary>
    public LocalText? About { get; init; }
}

public sealed record LocalText(string En, string Ms);

/// <summary>A cup someone logged, at a place or at home. It never says who.</summary>
/// <param name="DrinkSlug">Null for a home brew, and for a drink that is not on our list and is shown as it was typed.</param>
public sealed record LatestCupDto(
    string? Drink,
    string? DrinkSlug,
    Guid? PlaceId,
    string? Place,
    string? Area,
    Guid? RecipeId,
    string? Recipe,
    Reaction Reaction,
    DateTime LoggedAt);

public sealed record RecipeMatchDto(Guid Id, string Title);

/// <param name="PlaceTotal">How many places match, which can be more than are listed.</param>
public sealed record SearchResultsDto(
    IReadOnlyList<PlaceSummaryDto> Places,
    int PlaceTotal,
    IReadOnlyList<DrinkSummaryDto> Drinks,
    IReadOnlyList<RecipeMatchDto> Recipes);

public interface ICatalogSearch
{
    Task<IReadOnlyList<AreaDto>> GetAreasAsync(CancellationToken cancellationToken);

    Task<SearchResultsDto> SearchAsync(CatalogQuery query, CancellationToken cancellationToken);

    /// <summary>Cafes that serve a drink, best rated for it first, and recipes to make it. Null when there is no such drink.</summary>
    Task<DrinkPlacesDto?> FindForDrinkAsync(string slug, DrinkPlacesQuery query, CancellationToken cancellationToken);

    /// <summary>What people logged last, newest first.</summary>
    Task<IReadOnlyList<LatestCupDto>> GetLatestCupsAsync(CancellationToken cancellationToken);

    /// <summary>A place that cups can be logged at, or null.</summary>
    Task<PlaceSummaryDto?> GetPlaceAsync(Guid id, bool includePending, CancellationToken cancellationToken);
}

/// <summary>A place as offered to anyone under the Open Database License.</summary>
public sealed record OpenPlaceDto(
    string? OsmId,
    string Name,
    PlaceKind Kind,
    string Area,
    string? Address,
    double? Latitude,
    double? Longitude,
    string? HoursText);

public sealed record OpenPlacesDto(string Attribution, string License, IReadOnlyList<OpenPlaceDto> Places);

/// <param name="Skipped">Outside Klang Valley, or without a name or position.</param>
/// <param name="GoneFromMap">Saved earlier but no longer on the map. They are kept, as people may have logged cups there.</param>
public sealed record PlaceImportResult(int Added, int Updated, int Skipped, int GoneFromMap);

public interface IPlaceImporter
{
    /// <summary>Downloads the current map data, then imports it.</summary>
    Task<PlaceImportResult> ImportFromMapAsync(CancellationToken cancellationToken);

    /// <summary>Imports an answer from OpenStreetMap's Overpass API.</summary>
    Task<PlaceImportResult> ImportAsync(Stream overpassJson, CancellationToken cancellationToken);

    Task<OpenPlacesDto> ExportAsync(CancellationToken cancellationToken);
}

/// <summary>The map service could not be reached or gave an incomplete answer. Nothing was changed.</summary>
public sealed class MapDataException(string message, Exception? inner = null) : Exception(message, inner);
