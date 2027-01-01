using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Cups;

/// <summary>A cup at a place, with a drink, or a home brew of a recipe.</summary>
/// <param name="Comparisons">The answers so far, in the order they were asked.</param>
/// <param name="SaveFirst">
/// Saves the cup at once, and asks afterwards. Apps from before 1.4.0 do not send it, and keep the cup until every question is answered.
/// </param>
public sealed record LogCupCommand(
    Guid? PlaceId,
    Guid? DrinkId,
    string? CustomDrink,
    Reaction Reaction,
    string? Note,
    bool IsPrivate,
    IReadOnlyList<ComparisonAnswer>? Comparisons,
    Guid? RecipeId = null,
    IReadOnlyList<AddOn>? AddOns = null,
    IReadOnlyList<QuickNote>? QuickNotes = null,
    bool SaveFirst = false);

/// <param name="Comparisons">Every answer so far, in the order they were asked.</param>
public sealed record CompareCupCommand(IReadOnlyList<ComparisonAnswer>? Comparisons);

/// <param name="Drink">For a home brew, the recipe's title. It has no place, area or drink category.</param>
public sealed record CupDto(
    Guid Id,
    Guid? PlaceId,
    string? Place,
    string? Area,
    string Drink,
    DrinkCategory? DrinkCategory,
    Reaction Reaction,
    decimal Score,
    int Rank,
    string? Note,
    bool IsPrivate,
    DateTime CreatedAt,
    decimal? Price,
    Guid? RecipeId,
    Guid? PhotoId,
    IReadOnlyList<AddOn> AddOns,
    IReadOnlyList<QuickNote> QuickNotes);

/// <summary>The saved cup, and the next question if one more answer makes its score more exact.</summary>
/// <param name="Saved">Null only for an app that does not save first, while there is a question.</param>
/// <param name="AcceptedComparisons">How many answers to keep before adding the next one.</param>
/// <param name="ListCount">How many cups are on the person's list.</param>
public sealed record LogCupResult(CupDto? CompareWith, int AcceptedComparisons, CupDto? Saved, int ListCount);

/// <summary>A cup that was logged on a phone before its owner signed in.</summary>
/// <param name="Id">Made on the phone, so that sending the same cup twice adds it once.</param>
public sealed record GuestCup(
    Guid Id,
    Guid? PlaceId,
    Guid? DrinkId,
    string? CustomDrink,
    Reaction Reaction,
    string? Note,
    bool IsPrivate,
    decimal? Price = null,
    Guid? RecipeId = null,
    IReadOnlyList<AddOn>? AddOns = null,
    IReadOnlyList<QuickNote>? QuickNotes = null);

/// <param name="Price">In ringgit, or null to take it away.</param>
public sealed record SetPriceCommand(decimal? Price);

/// <param name="Cups">Best first.</param>
public sealed record ImportCupsCommand(IReadOnlyList<GuestCup>? Cups);

/// <param name="Remaining">Cups over today's limit. The phone keeps them and sends them another day.</param>
public sealed record ImportCupsResult(int Imported, IReadOnlyList<Guid> Remaining);

public sealed record DrinkDto(Guid Id, string Slug, string Name, DrinkCategory Category, IReadOnlyList<string> Aliases);

/// <param name="Words">What people type for it.</param>
public sealed record AddOnDto(AddOn Id, AddOnGroup Group, IReadOnlyList<string> Words);

/// <param name="IsDifferent">The person has seen the similar places and says this is another one.</param>
public sealed record AddPlaceCommand(
    string? Name,
    PlaceKind Kind,
    string? AreaSlug,
    string? Address,
    double? Latitude,
    double? Longitude,
    bool IsDifferent);

/// <summary>Either the added place, or places that it may be a copy of.</summary>
/// <param name="IsSame">The one in <paramref name="Similar"/> is the same place, so it cannot be added again.</param>
public sealed record AddPlaceResult(PlaceSummaryDto? Added, IReadOnlyList<PlaceSummaryDto> Similar, bool IsSame = false);

public interface ICupService
{
    Task<IReadOnlyList<DrinkDto>> GetDrinksAsync(CancellationToken cancellationToken);

    /// <summary>Best first.</summary>
    Task<IReadOnlyList<CupDto>> GetListAsync(string subject, CancellationToken cancellationToken);

    Task<LogCupResult> LogAsync(string subject, LogCupCommand command, CancellationToken cancellationToken);

    /// <summary>Moves a cup to where the answers put it. Returns null when it is not on this person's list.</summary>
    Task<LogCupResult?> CompareAsync(
        string subject,
        Guid cupId,
        IReadOnlyList<ComparisonAnswer> answers,
        CancellationToken cancellationToken);

    /// <summary>
    /// Adds cups from before the person signed in. They keep their order, and mix with the cups already on the list by score.
    /// </summary>
    Task<ImportCupsResult> ImportAsync(string subject, ImportCupsCommand command, CancellationToken cancellationToken);

    /// <summary>Returns false when the cup is not this person's.</summary>
    Task<bool> SetPriceAsync(string subject, Guid cupId, decimal? price, CancellationToken cancellationToken);

    /// <summary>Takes a place and drink off the list, with its earlier cups. Returns false when it is not there.</summary>
    Task<bool> RemoveAsync(string subject, Guid cupId, CancellationToken cancellationToken);

    Task<AddPlaceResult> AddPlaceAsync(string subject, AddPlaceCommand command, CancellationToken cancellationToken);
}
