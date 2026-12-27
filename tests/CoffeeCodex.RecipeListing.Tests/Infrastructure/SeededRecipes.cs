using CoffeeCodex.Infrastructure.Recipes;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>The four test recipes, for tests that only read.</summary>
public sealed class SeededRecipes : IAsyncLifetime
{
    private TestApp _app = null!;

    internal RecipeReader Reader { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        await RecipeListingTestData.SeedAsync(_app.Catalogue);
        Reader = new RecipeReader(_app.Catalogue);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();
}
