using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Recipes;

namespace CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;

public sealed record RecipeDetailDto(
    Guid Id,
    string Slug,
    string Title,
    string Description,
    RecipeCategory Category,
    int BrewCount,
    AuthorDto Author,
    BrewSpecsDto? BrewSpecs,
    IReadOnlyList<IngredientDto> Ingredients,
    IReadOnlyList<StepDto> Steps,
    IReadOnlyList<ImageDto> Images,
    IReadOnlyList<string> Tags)
{
    /// <summary>How many times people logged that they brewed it. <see cref="BrewCount"/> counts page views.</summary>
    public int HomeBrews { get; init; }

    public string? TastesLike { get; init; }

    public RecipeLinkDto? RemixOf { get; init; }

    /// <summary>The main drink that it makes, or null when that is not on the list.</summary>
    public DrinkSummaryDto? Drink { get; init; }

    /// <summary>Up to 3, the main one first.</summary>
    public IReadOnlyList<DrinkSummaryDto> Drinks { get; init; } = [];

    /// <summary>What people who brewed it give it, or null below 3 people.</summary>
    public decimal? Rating { get; init; }

    public int Raters { get; init; }

    /// <summary>Null when the author has no account.</summary>
    public Guid? OwnerProfileId { get; init; }
}

public sealed record RecipeLinkDto(Guid Id, string Title);

public sealed record AuthorDto(
    Guid Id,
    string Name,
    string? AvatarUrl);

public sealed record BrewSpecsDto(
    decimal? CoffeeDoseInGrams,
    decimal? CoffeeYieldInGrams,
    int? MilkInMl,
    int? CupSizeInMl,
    DifficultyLevel Difficulty,
    int TimeInMinutes);

public sealed record IngredientDto(
    string Name,
    decimal QuantityValue,
    string Unit,
    int Position);

public sealed record StepDto(
    int StepNumber,
    string Instruction);

/// <param name="Url">Starts with <c>/photos/</c> when it is on this API.</param>
public sealed record ImageDto(
    Guid Id,
    string Url,
    string? Caption,
    int Position);
