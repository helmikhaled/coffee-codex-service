using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;
using CoffeeCodex.Application.Recipes.Queries.GetRecipes;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Recipes;

internal static class RecipeViews
{
    public static RecipeSummaryDto ToSummary(Recipe recipe) => new(
        recipe.Id,
        recipe.Slug,
        recipe.Title,
        recipe.Category,
        recipe.GetShownImages().FirstOrDefault()?.Url,
        recipe.BrewCount,
        recipe.Author.Name,
        recipe.BrewSpecs?.Difficulty)
    {
        Drink = FindDrinks(recipe).FirstOrDefault(),
        Drinks = FindDrinks(recipe),
        Rating = recipe.CrowdScore,
        Raters = recipe.Raters,
        TimeInMinutes = recipe.BrewSpecs?.TimeInMinutes,
    };

    /// <summary>What the author chose, or else what the title says. Coffee with tonic is an espresso tonic, whatever its title.</summary>
    public static IReadOnlyList<DrinkSummaryDto> FindDrinks(Recipe recipe)
    {
        var chosen = recipe.Drinks.Select(id => StartingLists.AllDrinks.FirstOrDefault(drink => drink.Id == id));
        if (recipe.Drinks.Count == 0 && StartingLists.FindDrink(recipe.Title, recipe.TastesLike) is { } named)
        {
            var hasTonic = recipe.Ingredients.Exists(item => item.Name.Contains("tonic", StringComparison.OrdinalIgnoreCase));
            chosen = [hasTonic ? StartingLists.FindDrink("Espresso Tonic") : named];
        }

        return chosen.OfType<Drink>().Distinct().Select(DrinkSummaryDto.From).ToList();
    }

    /// <param name="withNewPhotos">Whether to give the photos as the author left them, also those that wait for a moderator.</param>
    public static RecipeDetailDto ToDetail(
        Recipe recipe,
        IReadOnlyDictionary<Guid, Row<Recipe>> all,
        bool withNewPhotos)
    {
        var original = all.GetValueOrDefault(recipe.RemixOfId ?? Guid.Empty)?.Value;
        return new RecipeDetailDto(
            recipe.Id,
            recipe.Slug,
            recipe.Title,
            recipe.Description,
            recipe.Category,
            recipe.BrewCount,
            new AuthorDto(recipe.Author.Id, recipe.Author.Name, recipe.Author.AvatarUrl),
            recipe.BrewSpecs is { } specs
                ? new BrewSpecsDto(
                    specs.CoffeeDoseInGrams,
                    specs.CoffeeYieldInGrams,
                    specs.MilkInMl,
                    specs.CupSizeInMl,
                    specs.Difficulty,
                    specs.TimeInMinutes)
                : null,
            recipe.Ingredients.Select((item, index) => new IngredientDto(item.Name, item.QuantityValue, item.Unit, index + 1)).ToList(),
            recipe.Steps.Select((step, index) => new StepDto(index + 1, step)).ToList(),
            (withNewPhotos ? recipe.Images : recipe.GetShownImages())
                .Select((image, index) => new ImageDto(image.Id, image.Url, image.Caption, index + 1))
                .ToList(),
            recipe.Tags.Order(StringComparer.Ordinal).ToList())
        {
            HomeBrews = recipe.HomeBrews,
            TastesLike = recipe.TastesLike,
            RemixOf = original?.Status == RecipeStatus.Live ? new RecipeLinkDto(original.Id, original.Title) : null,
            Drink = FindDrinks(recipe).FirstOrDefault(),
            Drinks = FindDrinks(recipe),
            Rating = recipe.CrowdScore,
            Raters = recipe.Raters,
            OwnerProfileId = recipe.OwnerProfileId,
        };
    }
}
