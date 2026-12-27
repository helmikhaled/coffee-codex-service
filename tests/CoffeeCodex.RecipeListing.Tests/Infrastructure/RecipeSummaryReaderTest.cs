using CoffeeCodex.Application.Recipes.Queries.GetRecipes;
using CoffeeCodex.Infrastructure.Recipes;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class RecipeSummaryReaderTest(SeededRecipes seeded) : IClassFixture<SeededRecipes>
{
    [Fact]
    public async Task GetRecipesAsync_ReturnsPagedResultsWithTotalCount()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(Page: 1, PageSize: 2));

        Assert.Equal(4, response.TotalCount);
        Assert.Equal(2, response.Items.Count);
        Assert.Equal(1, response.Page);
        Assert.Equal(2, response.PageSize);
    }

    [Fact]
    public async Task GetRecipesAsync_OrdersByDisplayOrderThenId()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(Page: 1, PageSize: 4));

        Assert.Collection(
            response.Items,
            item => Assert.Equal("espresso-tonic", item.Slug),
            item => Assert.Equal("iced-maple-latte", item.Slug),
            item => Assert.Equal("matcha-cloud", item.Slug),
            item => Assert.Equal("affogato-float", item.Slug));
    }

    [Fact]
    public async Task GetRecipesAsync_SelectsThumbnailFromPositionOne()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(Page: 1, PageSize: 4));

        Assert.Equal(
            "https://cdn.example.com/recipes/espresso-tonic-thumb.jpg",
            response.Items[0].ThumbnailUrl);
    }

    [Fact]
    public async Task GetRecipesAsync_ReturnsNullThumbnailWhenRecipeHasNoImage()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(Page: 1, PageSize: 4));

        Assert.Null(response.Items[2].ThumbnailUrl);
    }

    [Fact]
    public async Task GetRecipesAsync_ReturnsEmptySetWhenNoRecipesExist()
    {
        await using var app = await TestApp.StartAsync();
        var reader = new RecipeReader(app.Catalogue);

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(Page: 1, PageSize: 12));

        Assert.Empty(response.Items);
        Assert.Equal(0, response.TotalCount);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenCategoryFilterIsProvided_ReturnsOnlyMatchingCategory()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Category: "Modern"));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("matcha-cloud", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenTagFilterIsProvided_ReturnsMatchingRecipes()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Tags: ["citrus"]));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("espresso-tonic", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenMultipleTagsAreProvided_UsesOrMatching()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Tags: ["citrus", "iced"]));

        Assert.Equal(2, response.TotalCount);
        Assert.Collection(
            response.Items,
            item => Assert.Equal("espresso-tonic", item.Slug),
            item => Assert.Equal("iced-maple-latte", item.Slug));
    }

    [Fact]
    public async Task GetRecipesAsync_WhenCategoryAndTagFiltersAreCombined_AppliesAndSemantics()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Category: "Iced",
            Tags: ["citrus", "iced"]));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("iced-maple-latte", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenFiltersAreApplied_PreservesPaginationAndTotalCount()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 2,
            Tags: ["citrus", "iced", "dessert"]));

        Assert.Equal(3, response.TotalCount);
        Assert.Equal(2, response.Items.Count);
        Assert.Collection(
            response.Items,
            item => Assert.Equal("espresso-tonic", item.Slug),
            item => Assert.Equal("iced-maple-latte", item.Slug));
    }

    [Fact]
    public async Task GetRecipesAsync_WhenNoFilteredMatchesExist_ReturnsEmptyItemsAndZeroTotalCount()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Tags: ["non-existent-tag"]));

        Assert.Equal(0, response.TotalCount);
        Assert.Empty(response.Items);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchMatchesTitle_ReturnsMatchingRecipes()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Search: "affogato"));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("affogato-float", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchMatchesTag_ReturnsMatchingRecipes()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Search: "sparkling"));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("espresso-tonic", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchMatchesIngredient_ReturnsMatchingRecipes()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Search: "maple syrup"));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("iced-maple-latte", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchIsCaseInsensitive_ReturnsMatchingRecipes()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Search: "MaTcHa"));

        Assert.Equal(2, response.TotalCount);
        Assert.Collection(
            response.Items,
            item => Assert.Equal("matcha-cloud", item.Slug),
            item => Assert.Equal("iced-maple-latte", item.Slug));
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchAndCategoryAreCombined_UsesAndSemantics()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Category: "Modern",
            Search: "matcha"));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("matcha-cloud", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchAndTagAreCombined_UsesAndSemantics()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Tags: ["citrus"],
            Search: "espresso"));

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("espresso-tonic", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchMatchesTitleAndIngredient_TitleMatchesArePrioritized()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Search: "matcha"));

        Assert.Equal(2, response.TotalCount);
        Assert.Collection(
            response.Items,
            item => Assert.Equal("matcha-cloud", item.Slug),
            item => Assert.Equal("iced-maple-latte", item.Slug));
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchIsApplied_PreservesPaginationAndTotalCount()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 1,
            Search: "matcha"));

        Assert.Equal(2, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("matcha-cloud", response.Items[0].Slug);
    }

    [Fact]
    public async Task GetRecipesAsync_WhenSearchHasNoMatches_ReturnsEmptyItemsAndZeroTotalCount()
    {
        var reader = seeded.Reader;

        var response = await reader.GetRecipesAsync(new GetRecipesQuery(
            Page: 1,
            PageSize: 12,
            Search: "does-not-exist"));

        Assert.Equal(0, response.TotalCount);
        Assert.Empty(response.Items);
    }
}
