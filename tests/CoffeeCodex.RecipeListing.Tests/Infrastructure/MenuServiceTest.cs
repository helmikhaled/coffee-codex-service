using System.Text;
using CoffeeCodex.Application;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class MenuServiceTest : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 7, 1, 4, 0, 0, TimeSpan.Zero);
    private static readonly Guid Cortado = StartingLists.IdFor("drink", "cortado");
    private static readonly Guid Latte = StartingLists.IdFor("drink", "latte");

    private readonly Clock _clock = new() { Now = Noon };
    private TestApp _app = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync(_clock);
        foreach (var person in new[] { "ali", "siti" })
        {
            await _app.AddPersonAsync(person, Noon.UtcDateTime.AddDays(-30));
        }

        await _app.AddPersonAsync("mod", Noon.UtcDateTime.AddDays(-30), ProfileRole.Moderator);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task ACafe_IsListedForWhatPeopleHadOrSay_AndElseOnlyAskedAbout()
    {
        var (had, said, unknown) = (await AddPlaceAsync("Had"), await AddPlaceAsync("Said"), await AddPlaceAsync("Unknown"));
        await LogAsync("ali", had);
        await AnswerAsync("siti", said, true);

        var found = await FindAsync();

        Assert.Equal(["Had", "Said"], Names(found));
        Assert.Equal(Noon.UtcDateTime, found.Places[0].LastHadAt);
        Assert.Equal((1, 0), (found.Places[0].HadBy, found.Places[1].HadBy));
        Assert.Equal(1, found.Places[1].SaidYes);
        Assert.Null(found.Places[1].MenuCheckedAt);
        Assert.Equal(unknown, Assert.Single(found.Ask).Id);
    }

    [Fact]
    public async Task ACafe_IsTakenOff_WhenTwoPeopleOrAModeratorSayNo_UntilSomeoneHasItAgain()
    {
        var place = await AddPlaceAsync("One");
        await LogAsync("ali", place);
        _clock.Now = Noon.AddHours(1);
        await AnswerAsync("siti", place, false);
        Assert.Single((await FindAsync()).Places);

        await AnswerAsync("ali", place, false);
        var gone = await FindAsync();
        Assert.Empty(gone.Places);
        Assert.Empty(gone.Ask);

        _clock.Now = Noon.AddHours(2);
        await LogAsync("siti", place);
        Assert.Single((await FindAsync()).Places);

        _clock.Now = Noon.AddHours(3);
        await AnswerAsync("mod", place, false);
        Assert.Empty((await FindAsync()).Places);
    }

    [Fact]
    public async Task APrivateCup_NeverShowsThatSomeoneHadIt()
    {
        var place = await AddPlaceAsync("One");
        await LogAsync("ali", place, isPrivate: true);

        var found = await FindAsync();

        Assert.Empty(found.Places);
        Assert.Equal(place, Assert.Single(found.Ask).Id);
    }

    [Fact]
    public async Task AChainMenu_CoversEveryOutlet_AndOnlyTheNearestShows_AfterOtherCafes()
    {
        await AddPlaceAsync("Far outlet", chain: "zus-coffee", latitude: 3.17);
        await AddPlaceAsync("Near outlet", chain: "zus-coffee", latitude: 3.131);
        await AddPlaceAsync("Other chain", chain: "starbucks", latitude: 3.131);
        var own = await AddPlaceAsync("Own menu", latitude: 3.19);
        await SaveMenuAsync(MenuService.ChainId("zus-coffee"), [Cortado, Cortado], "https://example.com/menu");
        await SaveMenuAsync(own, [Cortado]);

        var near = await FindAsync(new DrinkPlacesQuery(null, 3.13, 101.671));

        Assert.Equal(["Own menu", "Near outlet"], Names(near));
        Assert.Equal(Noon.UtcDateTime, near.Places[1].MenuCheckedAt);
        Assert.Empty(near.Ask);

        // A menu without the drink is an answer too, and one without drinks is a menu we do not know.
        await SaveMenuAsync(own, [Latte]);
        var without = await FindAsync();
        Assert.Equal(["Far outlet"], Names(without));
        Assert.Empty(without.Ask);
        await SaveMenuAsync(own, []);
        Assert.Equal(own, Assert.Single((await FindAsync()).Ask).Id);
    }

    [Fact]
    public async Task Menus_ListEveryChain_MostOutletsFirst_ThenCafesWithTheirOwn()
    {
        await AddPlaceAsync("Outlet", chain: "gigi-coffee");
        var own = await AddPlaceAsync("Own");
        await SaveMenuAsync(own, [Latte], " https://example.com ");

        var menus = await _app.UseAsync((IMenuService service) => service.GetAllAsync(default));

        Assert.Equal(StartingLists.Chains.Count + 1, menus.Count);
        Assert.Equal(("Gigi Coffee", 1, true), (menus[0].Name, menus[0].Outlets, menus[0].IsChain));
        Assert.Null(menus[0].CheckedAt);
        Assert.Equal(("Own, Bangsar", "https://example.com"), (menus[^1].Name, menus[^1].Source));
        Assert.Equal([Latte], menus[^1].Drinks);
    }

    [Fact]
    public async Task Cafes_AreListedByHowSureWeAre_ThenNearestFirst()
    {
        await AddPlaceAsync("Chain", chain: "zus-coffee", latitude: 3.1301);
        var (oneYes, twoYes, oldCup) = (await AddPlaceAsync("One yes", latitude: 3.131), await AddPlaceAsync("Two yes", latitude: 3.133), await AddPlaceAsync("Old cup", latitude: 3.132));
        var (farCup, menu) = (await AddPlaceAsync("Recent cup", latitude: 3.15), await AddPlaceAsync("Menu", latitude: 3.14));
        await LogAsync("ali", oldCup);
        await SaveMenuAsync(MenuService.ChainId("zus-coffee"), [Cortado]);

        _clock.Now = Noon.AddDays(91);
        await SaveMenuAsync(menu, [Cortado]);
        await LogAsync("siti", farCup);
        await AnswerAsync("ali", oneYes, true);
        await AnswerAsync("ali", twoYes, true);
        await AnswerAsync("siti", twoYes, true);

        var near = new DrinkPlacesQuery(null, 3.13, 101.671);
        Assert.Equal(["Menu", "Recent cup", "Old cup", "Two yes", "Chain", "One yes"], Names(await FindAsync(near)));

        // Half a year later neither the cup nor the menu is recent.
        _clock.Now = Noon.AddDays(91).AddMonths(7);
        Assert.Equal(["Old cup", "Two yes", "Menu", "Recent cup", "Chain", "One yes"], Names(await FindAsync(near)));
    }

    [Fact]
    public async Task Mistakes_AreRefused()
    {
        var place = await AddPlaceAsync("One");
        await RefusedAsync(RefusalReason.Invalid, () => SaveMenuAsync(place, [Guid.NewGuid()]));
        await RefusedAsync(RefusalReason.Invalid, () => SaveMenuAsync(place, [Latte], "javascript:alert(1)"));
        await RefusedAsync(RefusalReason.NotFound, () => SaveMenuAsync(Guid.NewGuid(), [Latte]));
        await RefusedAsync(RefusalReason.NotFound, () => AnswerAsync("ali", Guid.NewGuid(), true));
        await RefusedAsync(RefusalReason.NotFound, () => AnswerAsync("ali", place, true, Guid.NewGuid()));
    }

    [Fact]
    public async Task Answers_AreLimitedEachDay_ButCanBeChanged()
    {
        var drinks = StartingLists.AllDrinks.Select(drink => drink.Id).ToList();
        var (place, other) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"));
        var ali = await _app.MemberAsync("ali");
        await _app.Storage.SaveAsync(
            Tables.Members,
            Catalogue.Key(ali.Profile.Id),
            drinks.Select(drink => (Place: place, Drink: drink))
                .Concat(drinks.Select(drink => (Place: other, Drink: drink)))
                .Take(50)
                .Select(asked => Change.Add(
                    Members.AnswerKey(asked.Place, asked.Drink),
                    new DrinkAnswer(asked.Place, asked.Drink, true, Noon.UtcDateTime)))
                .ToList(),
            default);

        await RefusedAsync(RefusalReason.DailyLimit, () => AnswerAsync("ali", other, true, drinks[^1]));
        await AnswerAsync("ali", place, false, drinks[0]);
        Assert.False((await _app.MemberAsync("ali")).Answers.Single(answer => answer.PlaceId == place && answer.DrinkId == drinks[0]).Serves);
        _clock.Now = Noon.AddDays(1);
        await AnswerAsync("ali", other, true, drinks[^1]);
    }

    [Fact]
    public async Task Import_LoadsCheckedMenus_AndNothingWhenOneIsWrong()
    {
        await AddPlaceAsync("Outlet", chain: "zus-coffee");
        const string Good = """{"chain":"zus-coffee","source":"https://example.com","checkedOn":"2026-06-30","drinks":["cortado"]}""";
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync($$"""[{{Good}},{"chain":"starbucks","checkedOn":"2026-06-30","drinks":["petrol"]}]"""));
        Assert.Empty((await FindAsync()).Places);

        Assert.Equal(1, await ImportAsync($"[{Good}]"));
        Assert.Equal(new DateTime(2026, 6, 30, 0, 0, 0, DateTimeKind.Utc), Assert.Single((await FindAsync()).Places).MenuCheckedAt);
    }

    private Task<int> ImportAsync(string json) =>
        _app.UseAsync((MenuService service) => service.ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)), default));

    private static async Task RefusedAsync(RefusalReason reason, Func<Task> act) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<RefusedException>(act)).Reason);

    private static IEnumerable<string> Names(DrinkPlacesDto found) => found.Places.Select(place => place.Place.Name);

    private async Task<DrinkPlacesDto> FindAsync(DrinkPlacesQuery? query = null)
    {
        await _app.WorkAsync();
        return (await _app.UseAsync((ICatalogSearch search) =>
            search.FindForDrinkAsync("cortado", query ?? new DrinkPlacesQuery("bangsar", null, null), default)))!;
    }

    private Task SaveMenuAsync(Guid id, Guid[] drinks, string? source = null) => _app.UseAsync(async (IMenuService service) =>
    {
        await service.SaveAsync("mod", id, new SaveMenuCommand(drinks, source), default);
        return true;
    });

    private Task AnswerAsync(string person, Guid place, bool serves, Guid? drink = null) => _app.UseAsync(async (IMenuService service) =>
    {
        await service.AnswerAsync(person, new AnswerDrinkCommand(place, drink ?? Cortado, serves), default);
        return true;
    });

    private Task LogAsync(string person, Guid place, bool isPrivate = false) => _app.UseAsync((ICupService cups) =>
        cups.LogAsync(person, new LogCupCommand(place, Cortado, null, Reaction.Loved, null, isPrivate, []), default));

    private async Task<Guid> AddPlaceAsync(string name, string? chain = null, double latitude = 3.13)
    {
        var place = TestApp.NewPlace(name, Noon.UtcDateTime);
        (place.ChainSlug, place.Latitude, place.Longitude) = (chain, latitude, 101.671);
        place.Kind = chain is null ? PlaceKind.Other : PlaceKind.ChainOutlet;
        await _app.AddAsync(Catalogue.PlacePartition, place.Id, place);
        return place.Id;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
