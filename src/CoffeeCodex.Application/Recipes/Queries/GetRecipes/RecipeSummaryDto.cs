using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Recipes;

namespace CoffeeCodex.Application.Recipes.Queries.GetRecipes;

public sealed record RecipeSummaryDto(
    Guid Id,
    string Slug,
    string Title,
    RecipeCategory Category,
    string? ThumbnailUrl,
    int BrewCount,
    string AuthorName,
    DifficultyLevel? Difficulty)
{
    /// <summary>The main drink that it makes, or null when that is not on the list.</summary>
    public DrinkSummaryDto? Drink { get; init; }

    /// <summary>Up to 3, the main one first.</summary>
    public IReadOnlyList<DrinkSummaryDto> Drinks { get; init; } = [];

    /// <summary>What people who brewed it give it, or null below 3 people.</summary>
    public decimal? Rating { get; init; }

    public int Raters { get; init; }

    public int? TimeInMinutes { get; init; }
}
