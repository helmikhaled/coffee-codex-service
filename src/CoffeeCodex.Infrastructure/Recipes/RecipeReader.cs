using CoffeeCodex.Application.Recipes.Commands.RecordRecipeView;
using CoffeeCodex.Application.Recipes.Queries.GetRandomRecipe;
using CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;
using CoffeeCodex.Application.Recipes.Queries.GetRecipes;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;
using CoffeeCodex.Shared.Pagination;

namespace CoffeeCodex.Infrastructure.Recipes;

/// <summary>What everyone can see of live recipes.</summary>
internal sealed class RecipeReader(Catalogue catalogue)
    : IRecipeSummaryReader, IRecipeDetailReader, IRecipeRandomReader, IRecipeViewRecorder
{
    public async Task<PagedResponse<RecipeSummaryDto>> GetRecipesAsync(
        GetRecipesQuery query,
        CancellationToken cancellationToken = default)
    {
        var recipes = await GetLiveAsync(cancellationToken);
        if (query.Category is not null)
        {
            var category = Enum.Parse<RecipeCategory>(query.Category, ignoreCase: false);
            recipes = recipes.Where(recipe => recipe.Category == category);
        }

        var tags = (query.Tags ?? []).Where(tag => !string.IsNullOrWhiteSpace(tag)).Select(tag => tag.Trim()).ToHashSet();
        if (tags.Count > 0)
        {
            recipes = recipes.Where(recipe => recipe.Tags.Exists(tags.Contains));
        }

        var search = query.Search?.Trim() ?? string.Empty;
        if (search.Length > 0)
        {
            recipes = recipes.Where(recipe => Matches(recipe.Title)
                || recipe.Tags.Exists(Matches)
                || recipe.Ingredients.Exists(ingredient => Matches(ingredient.Name)));
        }

        var found = recipes
            .OrderBy(recipe => Matches(recipe.Title) ? 0 : 1)
            .ThenBy(recipe => recipe.DisplayOrder)
            .ThenBy(recipe => recipe.Id)
            .ToList();
        return new PagedResponse<RecipeSummaryDto>(
            found.Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(RecipeViews.ToSummary)
                .ToList(),
            query.Page,
            query.PageSize,
            found.Count);

        bool Matches(string text) => text.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<RecipeDetailDto?> GetRecipeDetailAsync(
        GetRecipeDetailQuery query,
        CancellationToken cancellationToken = default)
    {
        var recipes = await catalogue.Recipes.GetAsync(cancellationToken);
        return recipes.GetValueOrDefault(query.Id)?.Value is { Status: RecipeStatus.Live } recipe
            ? RecipeViews.ToDetail(recipe, recipes, withNewPhotos: false)
            : null;
    }

    public async Task<RandomRecipeDto?> GetRandomRecipeAsync(
        GetRandomRecipeQuery query,
        CancellationToken cancellationToken = default)
    {
        var recipes = (await GetLiveAsync(cancellationToken)).ToList();
        return recipes.Count == 0 ? null : new RandomRecipeDto(recipes[Random.Shared.Next(recipes.Count)].Id);
    }

    public async Task<bool> RecordViewAsync(
        RecordRecipeViewCommand command,
        CancellationToken cancellationToken = default)
    {
        var recipe = await catalogue.ChangeRecipeAsync(
            command.Id,
            recipe =>
            {
                recipe.BrewCount++;
                return Task.FromResult(recipe.Status == RecipeStatus.Live);
            },
            cancellationToken);
        return recipe?.Status == RecipeStatus.Live;
    }

    private async Task<IEnumerable<Recipe>> GetLiveAsync(CancellationToken cancellationToken) =>
        (await catalogue.Recipes.GetAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(recipe => recipe.Status == RecipeStatus.Live);
}
