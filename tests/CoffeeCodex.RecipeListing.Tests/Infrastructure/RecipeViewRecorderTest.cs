using CoffeeCodex.Application.Recipes.Commands.RecordRecipeView;
using CoffeeCodex.Infrastructure.Recipes;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class RecipeViewRecorderTest
{
    [Fact]
    public async Task RecordViewAsync_WhenRecipeExists_IncrementsBrewCountByOne()
    {
        await using var app = await TestApp.StartAsync();
        await RecipeListingTestData.SeedAsync(app.Catalogue);
        var recorder = new RecipeReader(app.Catalogue);

        var wasRecorded = await recorder.RecordViewAsync(
            new RecordRecipeViewCommand(RecipeListingTestData.EspressoTonicId));

        var updatedRecipe = (await app.Catalogue.Recipes.RefreshAsync(default))[RecipeListingTestData.EspressoTonicId].Value;

        Assert.True(wasRecorded);
        Assert.Equal(125, updatedRecipe.BrewCount);
    }

    [Fact]
    public async Task RecordViewAsync_WhenRecipeDoesNotExist_ReturnsFalse()
    {
        await using var app = await TestApp.StartAsync();
        await RecipeListingTestData.SeedAsync(app.Catalogue);
        var recorder = new RecipeReader(app.Catalogue);

        var wasRecorded = await recorder.RecordViewAsync(new RecordRecipeViewCommand(Guid.NewGuid()));

        Assert.False(wasRecorded);
    }

    [Fact]
    public async Task RecordViewAsync_WhenCalledTwice_IncrementsBrewCountTwice()
    {
        await using var app = await TestApp.StartAsync();
        await RecipeListingTestData.SeedAsync(app.Catalogue);
        var recorder = new RecipeReader(app.Catalogue);

        var firstResult = await recorder.RecordViewAsync(
            new RecordRecipeViewCommand(RecipeListingTestData.EspressoTonicId));
        var secondResult = await recorder.RecordViewAsync(
            new RecordRecipeViewCommand(RecipeListingTestData.EspressoTonicId));

        var updatedRecipe = (await app.Catalogue.Recipes.RefreshAsync(default))[RecipeListingTestData.EspressoTonicId].Value;

        Assert.True(firstResult);
        Assert.True(secondResult);
        Assert.Equal(126, updatedRecipe.BrewCount);
    }

    [Fact]
    public async Task RecordViewAsync_ManyAtOnceOnTwoCopiesOfTheApi_CountsEachOne()
    {
        var prefix = TestApp.NewPrefix();
        await using var app = await TestApp.StartAsync(prefix: prefix);
        await using var other = await TestApp.StartAsync(prefix: prefix);
        await RecipeListingTestData.SeedAsync(app.Catalogue);

        var command = new RecordRecipeViewCommand(RecipeListingTestData.EspressoTonicId);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(number =>
            new RecipeReader(number % 2 == 0 ? app.Catalogue : other.Catalogue).RecordViewAsync(command)));

        Assert.Equal(132, (await app.Catalogue.Recipes.RefreshAsync(default))[command.Id].Value.BrewCount);
    }
}
