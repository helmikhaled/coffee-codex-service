using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class OverviewTest : IAsyncLifetime
{
    private static readonly DateTime LongAgo = DateTime.UtcNow.AddDays(-30);

    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.StartAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Places_SayWhatNeedsAttention_AndWhy()
    {
        await AddAsync("Kopi Baik");
        await AddAsync("Kopi Lost", place => (place.Latitude, place.Longitude) = (null, null));
        await AddAsync("Kopi Penang", place => (place.Latitude, place.Longitude) = (5.4164, 100.3327));
        await AddAsync("Kopi Hidden", place => place.Status = PlaceStatus.Hidden);
        await AddAsync("Kopi Closed", place => (place.Status, place.Latitude, place.Longitude) = (PlaceStatus.Closed, null, null));
        await AddAsync("Kopi Twin");
        await AddAsync("Kopi Twin Bangsar");
        await AddAsync("Kopi Twin", place => (place.Latitude, place.Longitude) = (3.0733, 101.6067));
        var reported = await AddAsync("Kopi Reported");
        await _app.AddPersonAsync("ali", LongAgo);
        await _app.UseAsync(async (IReportService reports) =>
        {
            await reports.ReportAsync("ali", new ReportCommand(ReportTarget.Place, reported, ReportReason.Closed, null), default);
            return true;
        });

        var all = await PlacesAsync();
        Assert.Equal((9, 6), (all.TotalCount, all.AttentionCount));
        var page = await PlacesAsync(attention: true);
        Assert.Equal((6, 6), (page.TotalCount, page.AttentionCount));
        Assert.Equal(
            [
                ("Kopi Hidden", Attention.Hidden),
                ("Kopi Lost", Attention.NoPosition),
                ("Kopi Penang", Attention.OutsideKlangValley),
                ("Kopi Reported", Attention.Reported),
                ("Kopi Twin", Attention.MaybeTwice),
                ("Kopi Twin Bangsar", Attention.MaybeTwice),
            ],
            page.Items.Select(place => (place.Name, Assert.Single(place.Attention))));
    }

    [Fact]
    public async Task Places_CountCupsAndMenus_AndSort()
    {
        var busy = await AddAsync("Busy");
        var chain = await AddAsync("Outlet", place => place.ChainSlug = "zus-coffee");
        await AddAsync("Quiet", place => place.CreatedAt = LongAgo.AddDays(1));
        var drinks = StartingLists.AllDrinks.Take(3).Select(drink => drink.Id).ToList();
        await _app.AddAsync(Catalogue.MenuPartition, busy, new Menu(drinks[..1], null, LongAgo));
        await _app.AddAsync(Catalogue.MenuPartition, MenuService.ChainId("zus-coffee"), new Menu(drinks, null, LongAgo));
        await _app.Storage.SaveAsync(
            Tables.ReadModels,
            Contributions.MemberPartition,
            [Add(new PlaceCups(busy, []) { Cups = 3 }), Add(new PlaceCups(busy, []), new PlaceCups(chain, []) { Cups = 2 })],
            default);

        Assert.Equal([("Busy", 4), ("Outlet", 2), ("Quiet", 0)], (await PlacesAsync(PlaceColumn.Cups, true)).Items.Select(place => (place.Name, place.Cups)));
        Assert.Equal([("Outlet", 3), ("Busy", 1), ("Quiet", 0)], (await PlacesAsync(PlaceColumn.Drinks, true)).Items.Select(place => (place.Name, place.Drinks)));
        Assert.Equal("Quiet", (await PlacesAsync(PlaceColumn.Added, true)).Items[0].Name);
        foreach (var column in Enum.GetValues<PlaceColumn>())
        {
            Assert.Equal(3, (await PlacesAsync(column)).Items.Count);
        }

        static Change Add(params PlaceCups[] places) =>
            Change.Add(Catalogue.Key(Guid.NewGuid()), Contribution.None with { Places = places });
    }

    [Fact]
    public async Task Places_AreFoundByNameAndArea_AndCutIntoPages()
    {
        for (var number = 1; number <= 5; number++)
        {
            await AddAsync($"Kopi {number}");
        }

        await AddAsync("Teh");
        var last = await PlacesAsync(search: "bangsar KOPI", page: 9, pageSize: 2);
        Assert.Equal((3, 5), (last.Page, last.TotalCount));
        Assert.Equal("Kopi 5", Assert.Single(last.Items).Name);
        Assert.Empty((await PlacesAsync(search: "nowhere")).Items);
    }

    [Fact]
    public async Task Recipes_SayWhatWaits_AndLeaveOutRemovedOnes()
    {
        var author = await _app.AddPersonAsync("author", LongAgo);
        await _app.AddRecipeAsync("Fine", RecipeStatus.Live, LongAgo, author);
        await _app.AddRecipeAsync("New", RecipeStatus.Pending, LongAgo, author);
        await _app.AddRecipeAsync("Gone", RecipeStatus.Removed, LongAgo);
        await AddRecipeAsync("Edited", []);
        await AddRecipeAsync("Pictures", [new RecipeImage(Guid.NewGuid(), "/photos/1", null, false, author)]);

        var all = await RecipesAsync();
        Assert.Equal((4, 3), (all.TotalCount, all.AttentionCount));
        Assert.Equal(
            [("Edited", Attention.Changed), ("New", Attention.WaitsForApproval), ("Pictures", Attention.NewPictures)],
            (await RecipesAsync(attention: true)).Items.Select(recipe => (recipe.Name, Assert.Single(recipe.Attention))));
        foreach (var column in Enum.GetValues<RecipeColumn>())
        {
            Assert.Equal(4, (await RecipesAsync(column)).Items.Count);
        }

        Task AddRecipeAsync(string title, List<RecipeImage> images)
        {
            var recipe = new Recipe
            {
                Id = Guid.CreateVersion7(),
                Title = title,
                Slug = title,
                Author = new Author(author, "author", null),
                OwnerProfileId = author,
                Images = images,
                CreatedAt = LongAgo,
                UpdatedAt = LongAgo.AddDays(1),
            };
            return _app.AddAsync(Catalogue.RecipePartition, recipe.Id, recipe);
        }
    }

    [Fact]
    public async Task ReadOnlyStorage_Reads_AndRefusesToSave()
    {
        await AddAsync("Kopi Baik");
        var settings = TestApp.Settings(_app.Prefix);
        settings["Storage:ReadOnly"] = "true";
        await using var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddInfrastructureServices(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider();
        await services.InitializeStorageAsync();

        var catalogue = services.GetRequiredService<Catalogue>();
        Assert.Single(await catalogue.Places.RefreshAsync(default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalogue.SaveAsync(
            Catalogue.PlacePartition,
            [Change.Add(Catalogue.Key(Guid.NewGuid()), TestApp.NewPlace("Kopi New", LongAgo))],
            default));
        Assert.Single(await _app.PlacesAsync());
    }

    private async Task<Guid> AddAsync(string name, Action<Place>? change = null)
    {
        var place = TestApp.NewPlace(name, LongAgo);
        (place.Latitude, place.Longitude) = (3.1291, 101.6711);
        change?.Invoke(place);
        await _app.AddAsync(Catalogue.PlacePartition, place.Id, place);
        return place.Id;
    }

    private Task<OverviewPageDto<PlaceOverviewDto>> PlacesAsync(
        PlaceColumn sort = PlaceColumn.Name,
        bool descending = false,
        string? search = null,
        bool attention = false,
        int page = 1,
        int pageSize = 20) =>
        _app.UseAsync((IOverview overview) => overview.GetPlacesAsync(new(search, sort, descending, attention, page, pageSize), default));

    private Task<OverviewPageDto<RecipeOverviewDto>> RecipesAsync(RecipeColumn sort = RecipeColumn.Name, bool attention = false) =>
        _app.UseAsync((IOverview overview) => overview.GetRecipesAsync(new(null, sort, false, attention, 1, 20), default));
}
