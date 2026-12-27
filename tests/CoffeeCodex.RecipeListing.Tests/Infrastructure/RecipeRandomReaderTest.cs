using CoffeeCodex.Application.Recipes.Queries.GetRandomRecipe;
using CoffeeCodex.Infrastructure.Recipes;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class RecipeRandomReaderTest(SeededRecipes seeded) : IClassFixture<SeededRecipes>
{
    [Fact]
    public async Task GetRandomRecipeAsync_WhenRecipesExist_ReturnsSeededRecipeId()
    {
        var reader = seeded.Reader;

        var result = await reader.GetRandomRecipeAsync(new GetRandomRecipeQuery());

        Assert.NotNull(result);
        Assert.Contains(
            result.Id,
            new[]
            {
                RecipeListingTestData.EspressoTonicId,
                RecipeListingTestData.IcedMapleLatteId,
                RecipeListingTestData.MatchaCloudId,
                RecipeListingTestData.AffogatoFloatId,
            });
    }

    [Fact]
    public async Task GetRandomRecipeAsync_WhenNoRecipesExist_ReturnsNull()
    {
        await using var app = await TestApp.StartAsync();
        var reader = new RecipeReader(app.Catalogue);

        var result = await reader.GetRandomRecipeAsync(new GetRandomRecipeQuery());

        Assert.Null(result);
    }
}
