using CoffeeCodex.Application;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Logging, limits and ratings, with several people at the same moment.</summary>
public sealed class CupServiceTest : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 4, 0, 0, TimeSpan.Zero);

    private readonly Clock _clock = new() { Now = Noon };
    private readonly Guid _latte = StartingLists.AllDrinks.Single(drink => drink.Slug == "latte").Id;
    private TestApp _app = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync(_clock);
        await AddPersonAsync("ali");
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Log_SavingFirst_KeepsTheCupWithoutAnswers_AndAnswersMoveIt()
    {
        var (first, second, third) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"), await AddPlaceAsync("Three"));
        await SaveFirstAsync("ali", first);
        var saved = await SaveFirstAsync("ali", second);
        Assert.Equal(("Two", "One", 2), (saved.Saved!.Place, saved.CompareWith!.Place, saved.ListCount));
        Assert.Equal(["Two", "One"], (await ListAsync("ali")).Select(cup => cup.Place));

        // The list has the cup once, wherever the answers put it.
        var moved = await CompareAsync("ali", saved.Saved.Id, [new(saved.CompareWith.Id, ComparisonResult.Worse)]);
        Assert.Equal((null, 2, 2), (moved!.CompareWith, moved.Saved!.Rank, moved.ListCount));
        Assert.Equal(["One", "Two"], (await ListAsync("ali")).Select(cup => cup.Place));
        Assert.Equal(moved.Saved.Score, (await ListAsync("ali"))[1].Score);

        // Leaving after the first of two questions keeps what was answered.
        var last = await SaveFirstAsync("ali", third);
        Assert.Equal((2, "Two"), (last.Saved!.Rank, last.CompareWith!.Place));
        var half = await CompareAsync("ali", last.Saved.Id, [new(last.CompareWith.Id, ComparisonResult.Better)]);
        Assert.Equal(("One", 1, 1), (half!.CompareWith!.Place, half.AcceptedComparisons, half.Saved!.Rank));
        var done = await CompareAsync(
            "ali",
            last.Saved.Id,
            [new(last.CompareWith.Id, ComparisonResult.Better), new(half.CompareWith.Id, ComparisonResult.Worse)]);
        Assert.Equal((null, 2), (done!.CompareWith, done.Saved!.Rank));
        Assert.Equal(["One", "Three", "Two"], (await ListAsync("ali")).Select(cup => cup.Place));

        var cups = (await _app.MemberAsync("ali")).Cups;
        Assert.Equal((3, 2), (cups.Count, cups[last.Saved.Id].Comparisons.Count));
    }

    [Fact]
    public async Task Compare_ACupOfSomeoneElse_FindsNothing()
    {
        await AddPersonAsync("siti");
        var saved = (await SaveFirstAsync("ali", await AddPlaceAsync("One"))).Saved!;
        await SaveFirstAsync("siti", await AddPlaceAsync("Two"));

        Assert.Null(await CompareAsync("siti", saved.Id, []));
    }

    [Fact]
    public void Drinks_KeepTheIdsThatPhonesRemember() =>
        Assert.Equal(Guid.Parse("d25ca391-5c49-1d55-3154-5b1c19f2e5b7"), _latte);

    [Fact]
    public async Task Log_AsksThenRanks_AndTheSamePlaceAndDrinkMovesInsteadOfRepeating()
    {
        var (first, second, third) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"), await AddPlaceAsync("Three"));

        var only = await LogAsync("ali", first);
        Assert.Equal((8.4m, 1, 1), (only.Saved!.Score, only.Saved.Rank, only.ListCount));

        var question = await UseAsync(cups => cups.LogAsync("ali", Cup(second), default));
        Assert.Equal((only.Saved.Id, null), (question.CompareWith!.Id, question.Saved));
        Assert.Single(await ListAsync("ali"));

        await LogAsync("ali", second, better: true);
        await LogAsync("ali", third, reaction: Reaction.Fine);
        Assert.Equal(["Two", "One", "Three"], (await ListAsync("ali")).Select(cup => cup.Place));

        await LogAsync("ali", second, reaction: Reaction.NotForMe);
        var list = await ListAsync("ali");
        Assert.Equal(["One", "Three", "Two"], list.Select(cup => cup.Place));
        Assert.Equal([1, 2, 3], list.Select(cup => cup.Rank));

        var cups = (await _app.MemberAsync("ali")).Cups.Values;
        Assert.Equal(4, cups.Count());
        Assert.Equal(1, cups.Sum(cup => cup.Comparisons.Count));
    }

    [Fact]
    public async Task Log_ATypedDrink_IsMatchedToTheListOrKeptAsTyped()
    {
        var place = await AddPlaceAsync("One");

        Assert.Equal("Cham", (await LogAsync("ali", place, custom: "Yuen Yeung")).Saved!.Drink);
        Assert.Equal("Durian Latte Bomb", (await LogAsync("ali", place, custom: " Durian Latte Bomb ")).Saved!.Drink);
        await LogAsync("ali", place, custom: "durian latte bomb");
        Assert.Equal(2, (await ListAsync("ali")).Count);

        await Assert.ThrowsAsync<RefusedException>(() => LogAsync("ali", place, custom: "!!!"));
        await Assert.ThrowsAsync<RefusedException>(() => LogAsync("ali", Guid.NewGuid()));
    }

    [Fact]
    public async Task Log_The31stCupInADay_IsRefusedUntilMidnightInMalaysia()
    {
        var place = await AddPlaceAsync("One");
        for (var i = 0; i < 28; i++)
        {
            await LogAsync("ali", place);
        }

        // Four at once for the last two: the lock must let only two through.
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            try
            {
                return (await LogAsync("ali", place)).Saved is not null;
            }
            catch (RefusedException exception) when (exception.Reason == RefusalReason.DailyLimit)
            {
                return false;
            }
        }));
        Assert.Equal(2, results.Count(saved => saved));
        Assert.Single(await ListAsync("ali"));

        _clock.Now = new DateTimeOffset(2026, 12, 26, 15, 59, 0, TimeSpan.Zero);
        await Assert.ThrowsAsync<RefusedException>(() => LogAsync("ali", place));
        _clock.Now = new DateTimeOffset(2026, 12, 26, 16, 0, 0, TimeSpan.Zero);
        Assert.NotNull((await LogAsync("ali", place)).Saved);
    }

    [Fact]
    public async Task Import_MixesByScore_ReplacesTheSameDrink_AndIsSafeToRepeat()
    {
        var places = new List<Guid>();
        foreach (var name in new[] { "One", "Two", "Three", "Four" })
        {
            places.Add(await AddPlaceAsync(name));
        }

        await LogAsync("ali", places[0]);
        await LogAsync("ali", places[1]);
        GuestCup[] cups =
        [
            Guest(places[2]),
            Guest(places[1]),
            Guest(places[3], Reaction.NotForMe),
            Guest(Guid.NewGuid()),
            Guest(places[3], custom: "!!!"),
            Guest(places[2]),
        ];

        // Two phones or a retry at the same moment: only one may add them.
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => ImportAsync("ali", cups)));
        Assert.Equal([0, 0, 3], results.Select(result => result.Imported).Order());
        Assert.All(results, result => Assert.Empty(result.Remaining));

        // One and Three both score 9.2, and the cup that was already there stays first.
        // The Two from the phone scores 7.5 and replaces the Two on the list.
        var list = await ListAsync("ali");
        Assert.Equal(["One", "Three", "Two", "Four"], list.Select(cup => cup.Place));
        Assert.Equal([1, 2, 3, 4], list.Select(cup => cup.Rank));
        Assert.Equal(cups[1].Id, list[2].Id);
    }

    [Fact]
    public async Task Import_OverTheDailyLimit_LeavesTheRestForAnotherDay()
    {
        var place = await AddPlaceAsync("One");
        var cups = Enumerable.Range(0, 32).Select(i => Guest(place, custom: $"Special {i}")).ToArray();

        var first = await ImportAsync("ali", cups);
        Assert.Equal(30, first.Imported);
        Assert.Equal(cups[30..].Select(cup => cup.Id), first.Remaining);
        Assert.Equal(0, (await ImportAsync("ali", cups[30..])).Imported);

        _clock.Now = Noon.AddDays(1);
        Assert.Equal(2, (await ImportAsync("ali", cups[30..])).Imported);
        Assert.Equal(32, (await ListAsync("ali")).Count);
        await Assert.ThrowsAsync<RefusedException>(() => ImportAsync("ali", new GuestCup[101]));
    }

    [Fact]
    public async Task Remove_TakesTheDrinkOffTheList_ButOnlyForItsOwner()
    {
        await AddPersonAsync("siti");
        var (first, second) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"));
        await LogAsync("ali", first);
        await LogAsync("ali", first);
        await LogAsync("ali", second);
        var cup = (await ListAsync("ali")).Single(cup => cup.Place == "One");

        Assert.False(await UseAsync(cups => cups.RemoveAsync("siti", cup.Id, default)));
        Assert.True(await UseAsync(cups => cups.RemoveAsync("ali", cup.Id, default)));

        var left = Assert.Single(await ListAsync("ali"));
        Assert.Equal(("Two", 1, 8.4m), (left.Place, left.Rank, left.Score));
        Assert.Single((await _app.MemberAsync("ali")).Cups);
    }

    [Fact]
    public async Task AddPlace_WarnsAboutCopies_AndShowsToEveryoneAfterTwoOthersLogThere()
    {
        await AddPersonAsync("siti");
        await AddPersonAsync("mei");
        await AddPlaceAsync("Kedai Kopi Seng Huat");
        var command = new AddPlaceCommand("Kopi Seng Haut", PlaceKind.Kopitiam, "bangsar", null, null, null, false);

        var warning = await UseAsync(cups => cups.AddPlaceAsync("ali", command, default));
        Assert.Null(warning.Added);
        Assert.Equal("Kedai Kopi Seng Huat", Assert.Single(warning.Similar).Name);

        var added = (await UseAsync(cups => cups.AddPlaceAsync("ali", command with { IsDifferent = true }, default))).Added!;
        Assert.True(added.IsPending);
        Assert.DoesNotContain(await SearchAsync(new CatalogQuery("haut")), place => place.Id == added.Id);
        Assert.Contains(await SearchAsync(new CatalogQuery("haut", IncludePending: true)), place => place.Id == added.Id);

        await LogAsync("ali", added.Id);
        await LogAsync("siti", added.Id);
        await LogAsync("siti", added.Id);
        Assert.DoesNotContain(await SearchAsync(new CatalogQuery("haut")), place => place.Id == added.Id);
        await LogAsync("mei", added.Id);
        Assert.Contains(await SearchAsync(new CatalogQuery("haut")), place => place.Id == added.Id);

        await Assert.ThrowsAsync<RefusedException>(() => UseAsync(cups =>
            cups.AddPlaceAsync("ali", command with { Name = "Far", Latitude = 5.4, Longitude = 100.3 }, default)));
        for (var i = 1; i < 10; i++)
        {
            await UseAsync(cups => cups.AddPlaceAsync("ali", command with { Name = $"Place {i}", IsDifferent = true }, default));
        }

        var refused = await Assert.ThrowsAsync<RefusedException>(() => UseAsync(cups =>
            cups.AddPlaceAsync("ali", command with { Name = "One more", IsDifferent = true }, default)));
        Assert.Equal(RefusalReason.DailyLimit, refused.Reason);
    }

    [Theory]
    [InlineData(ProfileRole.Moderator)]
    [InlineData(ProfileRole.Admin)]
    public async Task AddPlace_ByAModeratorOrAdmin_GoesOnPastTenADay(ProfileRole role)
    {
        await _app.AddPersonAsync("adder", Noon.UtcDateTime, role);

        for (var i = 0; i < 12; i++)
        {
            var command = new AddPlaceCommand($"Place {i}", PlaceKind.Specialty, "bangsar", null, null, null, true);
            Assert.NotNull((await UseAsync(cups => cups.AddPlaceAsync("adder", command, default))).Added);
        }
    }

    [Theory]
    [InlineData(ProfileRole.Member, false)]
    [InlineData(ProfileRole.Moderator, true)]
    [InlineData(ProfileRole.Admin, true)]
    public async Task AddPlace_ByAModeratorOrAdmin_ShowsToEveryoneAtOnce(ProfileRole role, bool isShown)
    {
        await _app.AddPersonAsync("adder", Noon.UtcDateTime, role);

        var added = (await UseAsync(cups => cups.AddPlaceAsync(
            "adder",
            new AddPlaceCommand("Coffee Stain", PlaceKind.Specialty, "bangsar", null, null, null, false),
            default))).Added!;

        Assert.Equal(!isShown, added.IsPending);
        Assert.Equal(isShown ? 1 : 0, (await SearchAsync(new CatalogQuery("coffee stain"))).Count);
    }

    [Fact]
    public async Task AddPlace_TheSameOneByManyPeopleAtOnce_IsAddedOnce()
    {
        string[] people = ["ali", "siti", "mei", "raj"];
        foreach (var person in people.Skip(1))
        {
            await AddPersonAsync(person);
        }

        var command = new AddPlaceCommand("Kopi Baru", PlaceKind.Kopitiam, "bangsar", null, null, null, false);
        var results = await Task.WhenAll(people.Select(person =>
            UseAsync(cups => cups.AddPlaceAsync(person, command, default))));

        Assert.Single(results, result => result.Added is not null);
        Assert.Equal(3, results.Count(result => result.Similar.Count == 1));

        // Different ones with the same name are allowed, and none fails on the web address.
        var different = await Task.WhenAll(people.Select((person, index) => UseAsync(cups => cups.AddPlaceAsync(
            person,
            command with { Name = "ZUS Coffee", Address = $"Jalan {person}", IsDifferent = true },
            default))));
        Assert.All(different, result => Assert.NotNull(result.Added));
    }

    [Theory]
    [InlineData("Coffee Stain Bangsar", "bangsar", "Jalan Telawi 3, 59100, Kuala Lumpur", null, null, true)]
    [InlineData("COFFEE STAIN", "bangsar", "No. 49, Jln Telawi 3", null, null, true)]
    [InlineData("Coffee Stain", "bangsar", null, null, null, true)]
    [InlineData("Coffee Stain", "ttdi", "Jalan Telawi 3", null, null, true)]
    [InlineData("Coffee Stain", "bangsar", null, 3.1315, 101.6715, true)]
    [InlineData("Coffee Stain", "bangsar", "Jalan Maarof", null, null, false)]
    [InlineData("Coffee Stain", "ttdi", null, 3.1424, 101.6293, false)]
    [InlineData("Coffee Stein", "bangsar", "Jalan Telawi 3", null, null, false)]
    public async Task AddPlace_AlreadyListed_IsNotAddedAgain_EvenWhenSaidToBeDifferent(
        string name, string area, string? address, double? latitude, double? longitude, bool isSame)
    {
        var first = TestApp.NewPlace("Coffee Stain Bangsar", Noon.UtcDateTime);
        (first.Address, first.Latitude, first.Longitude) = ("Jalan Telawi 3, 59100, Kuala Lumpur", 3.1308, 101.6709);
        await _app.AddAsync(Catalogue.PlacePartition, first.Id, first);

        var result = await UseAsync(cups => cups.AddPlaceAsync(
            "ali",
            new AddPlaceCommand(name, PlaceKind.Other, area, address, latitude, longitude, IsDifferent: true),
            default));

        Assert.Equal(isSame, result.IsSame);
        Assert.Equal(isSame ? 1 : 2, (await _app.PlacesAsync()).Count);
        if (isSame)
        {
            Assert.Equal(first.Id, Assert.Single(result.Similar).Id);
        }
    }

    [Theory]
    [InlineData("Lebuh Chulia, 10200 George Town", true)]
    [InlineData("Genting Highlands, 69000", true)]
    [InlineData("Jalan Telawi 3, 59100, Kuala Lumpur", false)]
    [InlineData("Jalan Besar, 68100 Batu Caves", false)]
    [InlineData("Persiaran Multimedia, 63100 Cyberjaya", false)]
    [InlineData("Lot 12345, Jalan Reko, 43000 Kajang", false)]
    [InlineData("Jalan Telawi 3", false)]
    public async Task AddPlace_WithAPostcodeOutsideKlangValley_IsRefused(string address, bool isRefused)
    {
        var command = new AddPlaceCommand("Kopi Jauh", PlaceKind.Other, "bangsar", address, null, null, false);

        var refusal = await Record.ExceptionAsync(() => UseAsync(cups => cups.AddPlaceAsync("ali", command, default)));

        Assert.Equal(isRefused, refusal is RefusedException { Reason: RefusalReason.Invalid });
        Assert.Equal(isRefused ? 0 : 1, (await _app.PlacesAsync()).Count);
    }

    [Fact]
    public async Task AddPlace_WithOnlyAnAddress_IsFoundNearby_ByItsStreet()
    {
        _app.Map.Answer = FakeMap.Telawi;
        await _app.AddPersonAsync("adder", Noon.UtcDateTime, ProfileRole.Moderator);
        var command = new AddPlaceCommand("Coffee Stain", PlaceKind.Specialty, "bangsar", "Jalan Telawi 3, 59100, Kuala Lumpur", null, null, false);

        var added = (await UseAsync(cups => cups.AddPlaceAsync("adder", command, default))).Added!;
        await LogAsync("ali", added.Id);
        await _app.WorkAsync();

        var near = Assert.Single((await ForDrinkAsync("latte", new DrinkPlacesQuery(null, 3.1315, 101.6710)))!.Places);
        Assert.Equal((added.Id, 0.5), (near.Place.Id, near.DistanceKm));
        Assert.Empty((await ForDrinkAsync("latte", new DrinkPlacesQuery(null, 5.4164, 100.3327)))!.Places);
        Assert.True(Assert.Single(await _app.PlacesAsync()).IsStreetPosition);

        // Someone who stands there, at the other end of the street.
        var again = await UseAsync(cups => cups.AddPlaceAsync("ali", command with { Latitude = 3.1340, Longitude = 101.6725 }, default));
        Assert.True(again.IsSame);
    }

    [Fact]
    public async Task AddPlace_KeepsThePositionOfThePerson_AndWorksWhenTheMapIsDown()
    {
        var command = new AddPlaceCommand("Coffee Stain", PlaceKind.Specialty, "bangsar", "Jalan Telawi 3", 3.1308, 101.6709, false);
        await UseAsync(cups => cups.AddPlaceAsync("ali", command, default));
        Assert.Empty(_app.Map.Asked);

        await UseAsync(cups => cups.AddPlaceAsync("ali", command with { Name = "Other", Address = "Jalan Maarof", Latitude = null, Longitude = null }, default));
        Assert.Single(_app.Map.Asked);

        var places = (await _app.PlacesAsync()).ToDictionary(place => place.Name);
        Assert.Equal((3.1308, false), (places["Coffee Stain"].Latitude, places["Coffee Stain"].IsStreetPosition));
        Assert.Null(places["Other"].Latitude);
    }

    [Fact]
    public async Task AddPlace_WithAKnownNameInAnotherArea_AsksFirst()
    {
        await AddPlaceAsync("Coffee Stain");

        var result = await UseAsync(cups => cups.AddPlaceAsync(
            "ali",
            new AddPlaceCommand("Coffee Stain TTDI", PlaceKind.Other, "ttdi", null, null, null, false),
            default));

        Assert.Null(result.Added);
        Assert.False(result.IsSame);
        Assert.Single(result.Similar);
    }

    [Fact]
    public async Task CafesForADrink_ListTheBestRatedForItFirst_AndMakeItYourself()
    {
        var (best, other, kopitiam) = (await AddPlaceAsync("Zed"), await AddPlaceAsync("Alpha"), Guid.CreateVersion7());
        var kopi = TestApp.NewPlace("Kopi Corner", Noon.UtcDateTime);
        kopi.Kind = PlaceKind.Kopitiam;
        await _app.AddAsync(Catalogue.PlacePartition, kopitiam, kopi);
        var recipe = await AddRecipeAsync("My Slow Latte", RecipeStatus.Live);
        await AddRecipeAsync("Secret Latte", RecipeStatus.Pending);
        foreach (var person in new[] { "ali", "siti", "mei" })
        {
            if (person != "ali")
            {
                await AddPersonAsync(person);
            }

            await LogAsync(person, best);
            await LogAsync(person, other, custom: "House special");
            await LogAsync(person, other, Reaction.NotForMe);
        }

        await SearchAsync(new CatalogQuery("zed"));
        var anywhere = await ForDrinkAsync("latte", new DrinkPlacesQuery(null, null, null));
        Assert.Equal([best, other], anywhere!.Places.Select(place => place.Place.Id));
        Assert.True(anywhere.Places[0].DrinkRating > anywhere.Places[1].DrinkRating);
        Assert.Equal(3, anywhere.Places[0].DrinkRaters);
        Assert.Equal(recipe, Assert.Single(anywhere.Recipes).Id);

        var unrated = await ForDrinkAsync("cortado", new DrinkPlacesQuery("bangsar", null, null));
        Assert.Empty(unrated!.Places);
        Assert.Equal(["Alpha", "Zed"], unrated.Ask.Select(place => place.Name).Order());
        Assert.Empty((await ForDrinkAsync("cortado", new DrinkPlacesQuery(null, null, null)))!.Places);
        Assert.Equal("Kopi Corner", Assert.Single((await ForDrinkAsync("kopi-o", new DrinkPlacesQuery("bangsar", null, null)))!.Ask).Name);
        Assert.Null(await ForDrinkAsync("petrol", new DrinkPlacesQuery(null, null, null)));
    }

    [Fact]
    public async Task CafesForADrink_NearAPosition_AreWithinTenKilometres_NearestFirst()
    {
        foreach (var (name, latitude) in new[] { ("Far", 3.30), ("Near", 3.131), ("Middle", 3.17) })
        {
            var place = TestApp.NewPlace(name, Noon.UtcDateTime);
            (place.Latitude, place.Longitude) = (latitude, 101.671);
            await _app.AddAsync(Catalogue.PlacePartition, place.Id, place);
        }

        var found = await ForDrinkAsync("latte", new DrinkPlacesQuery(null, 3.13, 101.671));

        Assert.Equal(["Near", "Middle"], found!.Ask.Select(place => place.Name));
    }

    [Fact]
    public async Task LatestCups_AreNewestFirst_AndLeaveOutWhatIsPrivate()
    {
        await AddPersonAsync("siti");
        var (one, two) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"));
        var recipe = await AddRecipeAsync("Slow Drip", RecipeStatus.Live);
        await LogAsync("ali", one);
        _clock.Now = Noon.AddMinutes(1);
        await LogAsync("ali", new LogCupCommand(null, null, null, Reaction.Fine, "My note", false, [], recipe));
        await LogAsync("siti", Cup(two) with { IsPrivate = true });

        var cups = await LatestAsync();
        Assert.Equal(["Slow Drip", "One"], cups.Select(cup => cup.Recipe ?? cup.Place));
        Assert.Equal("latte", cups[1].DrinkSlug);

        await _app.UseAsync(async (IProfileRepository profiles) =>
        {
            (await profiles.FindBySubjectAsync("ali", default))!.IsPrivate = true;
            return await profiles.TrySaveAsync(default);
        });
        Assert.Empty(await LatestAsync());
    }

    [Fact]
    public async Task LatestCups_ShowADrinkThatIsNotOnOurList_AsItWasTyped()
    {
        var place = await AddPlaceAsync("One");
        await LogAsync("ali", place, custom: "Mont Blanc");
        _clock.Now = Noon.AddMinutes(1);
        await LogAsync("ali", place, custom: "call 012-345 6789");

        var cup = Assert.Single(await LatestAsync());
        Assert.Equal(("Mont Blanc", null, "One"), (cup.Drink, cup.DrinkSlug, cup.Place));

        await _app.UseAsync(async (IProfileRepository profiles) =>
        {
            (await profiles.FindBySubjectAsync("ali", default))!.IsLeftOut = true;
            return await profiles.TrySaveAsync(default);
        });
        Assert.Empty(await LatestAsync());
    }

    [Theory]
    [InlineData("Mont Blanc", true)]
    [InlineData("Kopi Gu You (kaw)", true)]
    [InlineData("St. Ali No.5, 1:15", true)]
    [InlineData("Teh 3 Layer 2026", true)]
    [InlineData("www.example", false)]
    [InlineData("Latte at example.com", false)]
    [InlineData("https://t", false)]
    [InlineData("me@example", false)]
    [InlineData("call 012-345 6789", false)]
    public void TypedDrink_IsNotAWayToShareLinksOrNumbers(string name, bool canShow) =>
        Assert.Equal(canShow, TypedDrink.CanShow(name));

    [Theory]
    [InlineData("Dirty Latte", null, "dirty-latte")]
    [InlineData("Magic Coffee", null, "magic")]
    [InlineData("4:6 V60 Pour Over", null, "pour-over")]
    [InlineData("World AeroPress Champion 2025", null, "aeropress")]
    [InlineData("Americano Sunrise", null, "orange-americano")]
    [InlineData("Sunday Special", "ZUS Spanish Latte", "spanish-latte")]
    [InlineData("Tehran Nights", null, null)]
    public void FindDrink_TakesTheLongestNameInTheTitle(string title, string? tastesLike, string? slug) =>
        Assert.Equal(slug, StartingLists.FindDrink(title, tastesLike)?.Slug);

    private Task<DrinkPlacesDto?> ForDrinkAsync(string slug, DrinkPlacesQuery query) =>
        _app.UseAsync((ICatalogSearch search) => search.FindForDrinkAsync(slug, query, default));

    private async Task<IReadOnlyList<LatestCupDto>> LatestAsync()
    {
        await _app.WorkAsync();
        return await _app.UseAsync((ICatalogSearch search) => search.GetLatestCupsAsync(default));
    }

    [Fact]
    public async Task Ratings_NeedThreePeopleWhoCount_AndRankTheDrink()
    {
        var (good, poor, filler) = (await AddPlaceAsync("Zed Good"), await AddPlaceAsync("Alpha Poor"), await AddPlaceAsync("Middle"));
        foreach (var person in new[] { "siti", "mei", "raj" })
        {
            await AddPersonAsync(person);
        }

        await _app.AddPersonAsync("nobody", Noon.UtcDateTime.AddDays(-30), emailKey: null);

        foreach (var person in new[] { "ali", "siti", "nobody" })
        {
            await LogAsync(person, good);
            await LogAsync(person, poor, reaction: Reaction.NotForMe);
            await LogAsync(person, filler, reaction: Reaction.Fine);
        }

        Assert.All(await LattesAsync(), place => Assert.Null(place.DrinkRating));

        await LogAsync("mei", good);
        await LogAsync("mei", poor, reaction: Reaction.NotForMe);
        await LogAsync("mei", filler, reaction: Reaction.Fine);

        // Three count at each, as nobody knows the address of the fourth.
        // The average of all is (8.4 + 1.7 + 5.0) / 3 = 5.03, so good is (3 x 8.4 + 5 x 5.03) / 8.
        var ranked = await LattesAsync();
        Assert.Equal(["Zed Good", "Middle", "Alpha Poor"], ranked.Select(place => place.Place.Name));
        Assert.Equal([6.3m, 5.0m, 3.8m], ranked.Select(place => place.DrinkRating!.Value));
        Assert.All(ranked, place => Assert.Equal(3, place.DrinkRaters));
        Assert.Equal("Alpha Poor", (await SearchAsync(new CatalogQuery(null)))[0].Name);

        // The first cup of a new person counts at once.
        await _app.AddPersonAsync("newcomer", _clock.Now.UtcDateTime);
        await LogAsync("newcomer", good);
        Assert.Equal(4, (await LattesAsync())[0].DrinkRaters);

        async Task<IReadOnlyList<DrinkPlaceDto>> LattesAsync()
        {
            await _app.WorkAsync();
            return (await ForDrinkAsync("latte", new DrinkPlacesQuery(null, null, null)))!.Places;
        }
    }

    [Fact]
    public async Task QuickNotes_AreKept_AlsoFromAPhone_AndOddOnesAreNot()
    {
        var (one, two, three) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"), await AddPlaceAsync("Three"));
        QuickNote[] notes = [QuickNote.TooSweet, QuickNote.TooHot];
        Assert.Equal(notes, (await LogAsync("ali", Cup(one) with { QuickNotes = notes })).Saved!.QuickNotes);

        QuickNote[][] refused = [[QuickNote.Rich, QuickNote.Rich], [(QuickNote)99], [.. Enum.GetValues<QuickNote>().Take(5)]];
        foreach (var odd in refused)
        {
            await RefusedAsync(RefusalReason.Invalid, cups => cups.LogAsync("ali", Cup(two) with { QuickNotes = odd }, default));
        }

        await ImportAsync("ali", [Guest(two) with { QuickNotes = notes }, Guest(three) with { QuickNotes = refused[0] }]);
        var list = await ListAsync("ali");
        Assert.Equal(notes, list.Single(cup => cup.Place == "Two").QuickNotes);
        Assert.Empty(list.Single(cup => cup.Place == "Three").QuickNotes);
    }

    [Fact]
    public async Task YoungScores_ShowWhereMostPeopleAreNew_AndAModeratorCanLeaveThemOut()
    {
        var place = await AddPlaceAsync("One");
        await AddPersonAsync("siti");
        await _app.AddPersonAsync("mod", Noon.UtcDateTime.AddDays(-30), ProfileRole.Moderator);
        foreach (var person in new[] { "ali", "siti" })
        {
            await LogAsync(person, place);
        }

        var people = new List<Guid>();
        foreach (var person in new[] { "new1", "new2" })
        {
            people.Add(await _app.AddPersonAsync(person, Noon.UtcDateTime));
            await LogAsync(person, place);
        }

        // Two of four is not most of them.
        Assert.Empty((await YoungAsync()).Scores);
        people.Add(await _app.AddPersonAsync("new3", Noon.UtcDateTime));
        await LogAsync("new3", place);
        var score = Assert.Single((await YoungAsync()).Scores);
        Assert.Equal(("One", "Latte", 5), (score.Place, score.Drink, score.Raters));
        Assert.Equal(people.Order(), score.People.Select(person => person.Id).Order());

        foreach (var person in people)
        {
            Assert.Equal(LeaveOutResult.Changed, await LeaveOutAsync(person, true));
        }

        var young = await YoungAsync();
        Assert.Empty(young.Scores);
        Assert.Equal(3, young.LeftOut.Count);
        Assert.Null(await RatingAsync());

        await LeaveOutAsync(people[0], false);
        Assert.Equal(2, (await YoungAsync()).LeftOut.Count);
        Assert.NotNull(await RatingAsync());
        Assert.Equal(LeaveOutResult.NotAMember, await LeaveOutAsync((await _app.MemberAsync("mod")).Profile.Id, true));
        Assert.Equal(LeaveOutResult.NotFound, await LeaveOutAsync(Guid.NewGuid(), true));

        // After two days nobody is new.
        _clock.Now = Noon.AddHours(49);
        await LeaveOutAsync(people[1], false);
        Assert.Empty((await YoungAsync()).Scores);

        async Task<YoungScoresDto> YoungAsync()
        {
            await _app.WorkAsync();
            return await _app.UseAsync((IYoungScores scores) => scores.GetAsync(default));
        }

        async Task<decimal?> RatingAsync() => (await ForDrinkAsync("latte", new DrinkPlacesQuery(null, null, null)))!.Places.Single().DrinkRating;

        Task<LeaveOutResult> LeaveOutAsync(Guid id, bool isLeftOut) => _app.UseAsync((IProfileRepository profiles) =>
            new ProfileService(profiles, null!, null!, null!, _clock).LeaveOutAsync("mod", id, isLeftOut, default));
    }

    /// <summary>Each step again, late, or from the start must end with the same ratings, prices and counts.</summary>
    [Fact]
    public async Task ReadModels_AreTheSame_WhenAMessageRepeatsOrComesLate_AndAfterARebuild()
    {
        var (place, other) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"));
        var recipe = await AddRecipeAsync("Dirty Matcha", RecipeStatus.Live);
        string[] people = ["ali", "siti", "mei"];
        foreach (var person in people)
        {
            if (person != "ali")
            {
                await AddPersonAsync(person);
            }

            var cup = (await LogAsync(person, place)).Saved!;
            await UseAsync(cups => cups.SetPriceAsync(person, cup.Id, 12m, default));
            await LogAsync(person, other, reaction: Reaction.Fine);
            await LogAsync(person, Brew(recipe));
        }

        // All at once, on two copies of the API.
        await Task.WhenAll(_app.WorkAsync(), _app.WorkAsync());
        var expected = await SeenAsync();
        Assert.Contains("\"Raters\":3", expected);
        Assert.Contains("\"HomeBrews\":3", expected);
        Assert.Contains("\"Low\":12", expected);

        await _app.Changes.SendAsync((await _app.MemberAsync("ali")).Profile.Id, default);
        await _app.Changes.SendAsync(Guid.NewGuid(), default);
        await _app.WorkAsync();
        Assert.Equal(expected, await SeenAsync());

        // Losing all of it is no problem.
        foreach (var row in await _app.Storage.ListAsync(Tables.ReadModels, "member", default))
        {
            await _app.Storage.Client(Tables.ReadModels).DeleteEntityAsync(row);
        }

        await using var restarted = await TestApp.StartAsync(_clock, _app.Prefix);
        await restarted.ReadModels.RebuildAllAsync(default);
        Assert.Equal(expected, await SeenAsync());

        async Task<string> SeenAsync() => TableStorage.ToJson(new
        {
            Places = (await _app.PlacesAsync()).OrderBy(found => found.Id),
            Recipes = (await _app.Catalogue.Recipes.RefreshAsync(default)).Values.Select(row => row.Value),
        });
    }

    [Fact]
    public async Task Backup_BringsBackWhatWasLost_AndLeavesTheRest()
    {
        var place = await AddPlaceAsync("One");
        await LogAsync("ali", place);
        var backup = await _app.Nightly.BackUpAsync(default);

        var member = await _app.MemberAsync("ali");
        var partition = Catalogue.Key(member.Profile.Id);
        foreach (var row in await _app.Storage.ListAsync(Tables.Members, partition, default))
        {
            await _app.Storage.Client(Tables.Members).DeleteEntityAsync(row);
        }

        Assert.Empty(await ListAsync("ali"));
        Assert.Equal(3, await _app.Nightly.RestoreAsync(backup, default));
        Assert.Equal("One", Assert.Single(await ListAsync("ali")).Place);
        Assert.Equal(0, await _app.Nightly.RestoreAsync(backup, default));

        // Backups older than 30 days go away.
        _clock.Now = Noon.AddDays(31);
        await _app.Nightly.BackUpAsync(default);
        await Assert.ThrowsAsync<Azure.RequestFailedException>(() => _app.Nightly.RestoreAsync(backup, default));
    }

    private Task<Guid> AddPersonAsync(string name, TimeSpan? age = null) =>
        _app.AddPersonAsync(name, Noon.UtcDateTime - (age ?? TimeSpan.FromDays(30)));

    private Task<Guid> AddPlaceAsync(string name) => _app.AddPlaceAsync(name, Noon.UtcDateTime);

    private LogCupCommand Cup(Guid place, Reaction reaction = Reaction.Loved, string? custom = null) =>
        new(place, custom is null ? _latte : null, custom, reaction, null, false, []);

    [Fact]
    public async Task SetPrice_IsOnlyForTheOwner_AndRefusesImpossiblePrices()
    {
        await AddPersonAsync("siti");
        var place = await AddPlaceAsync("One");
        var cup = (await LogAsync("ali", place)).Saved!;

        Assert.False(await UseAsync(cups => cups.SetPriceAsync("siti", cup.Id, 12m, default)));
        Assert.True(await UseAsync(cups => cups.SetPriceAsync("ali", cup.Id, 12.5m, default)));
        foreach (var price in new[] { 0m, -1m, 0.49m, 1300m, 12.555m })
        {
            await Assert.ThrowsAsync<RefusedException>(() => UseAsync(cups => cups.SetPriceAsync("ali", cup.Id, price, default)));
        }

        Assert.Equal(12.5m, Assert.Single(await ListAsync("ali")).Price);
        Assert.True(await UseAsync(cups => cups.SetPriceAsync("ali", cup.Id, null, default)));
        Assert.Null(Assert.Single(await ListAsync("ali")).Price);

        await ImportAsync("siti", [Guest(place) with { Price = 9.9m }, Guest(place, custom: "Special") with { Price = 9999m }]);
        Assert.Equal([9.9m, null], (await ListAsync("siti")).Select(cup => cup.Price));
    }

    [Fact]
    public async Task Prices_ShowTheUsualRange_OnceThreePeopleWhoCountSharedOne()
    {
        var (place, other) = (await AddPlaceAsync("One"), await AddPlaceAsync("Two"));
        foreach (var person in new[] { "siti", "mei", "raj" })
        {
            await AddPersonAsync(person);
        }

        await _app.AddPersonAsync("nobody", Noon.UtcDateTime.AddDays(-30), emailKey: null);

        await PayAsync("ali", 99m);
        await PayAsync("ali", 12m);
        await PayAsync("siti", 13m);
        await PayAsync("nobody", 30m);
        await PayAsync("raj", 130m);
        Assert.All(await SearchAsync(new CatalogQuery(null)), found => Assert.Empty(found.Prices));

        // Ali's latest price replaces the first, raj's looks like 13.0 typed wrongly, and nobody knows the address of the last one.
        await PayAsync("mei", 14m);
        var found = await SearchAsync(new CatalogQuery("one"));
        Assert.Equal(new UsualPrice("Latte", 12m, 14m), Assert.Single(Assert.Single(found).Prices));

        _clock.Now = Noon.AddMonths(13);
        Assert.All(await SearchAsync(new CatalogQuery(null)), later => Assert.Empty(later.Prices));

        async Task PayAsync(string person, decimal price)
        {
            _clock.Now = _clock.Now.AddMinutes(1);
            var cup = (await LogAsync(person, place)).Saved!;
            await UseAsync(cups => cups.SetPriceAsync(person, cup.Id, price, default));
            await LogAsync(person, other);
            await LogAsync(person, other, reaction: Reaction.Fine);
        }
    }

    [Fact]
    public async Task HomeBrew_SitsOnTheSameList_AndHasNoPlaceDrinkOrPrice()
    {
        var place = await AddPlaceAsync("One");
        var recipe = await AddRecipeAsync("Dirty Matcha", RecipeStatus.Live);
        var pending = await AddRecipeAsync("Not yet", RecipeStatus.Pending);
        await LogAsync("ali", place);

        var brewed = (await LogAsync("ali", Brew(recipe), better: true)).Saved!;
        Assert.Equal(("Dirty Matcha", null, null, 1), (brewed.Drink, brewed.Place, brewed.DrinkCategory, brewed.Rank));
        Assert.Equal(recipe, brewed.RecipeId);
        await RefusedAsync(RefusalReason.Invalid, cups => cups.SetPriceAsync("ali", brewed.Id, 5m, default));
        await RefusedAsync(RefusalReason.NotFound, cups => cups.LogAsync("ali", Brew(pending), default));
        await RefusedAsync(RefusalReason.Invalid, cups => cups.LogAsync("ali", Brew(recipe) with { PlaceId = place }, default));
        await RefusedAsync(RefusalReason.Invalid, cups => cups.LogAsync("ali", Brew(recipe) with { DrinkId = _latte }, default));

        // Brewing it again moves it, and both brews count.
        await LogAsync("ali", Brew(recipe) with { Reaction = Reaction.Fine });
        Assert.Equal(["Latte", "Dirty Matcha"], (await ListAsync("ali")).Select(cup => cup.Drink));
        await _app.WorkAsync();
        Assert.Equal(2, (await _app.UseAsync((IRecipeDetailReader recipes) => recipes.GetRecipeDetailAsync(new(recipe))))!.HomeBrews);

        // From a phone: one brew replaces the one on the list, and an unavailable recipe is skipped.
        var id = Guid.NewGuid();
        GuestCup Home(Guid cupId, Guid recipeId) => new(cupId, null, null, null, Reaction.Loved, null, false, 9m, recipeId);
        Assert.Equal(1, (await ImportAsync("ali", [Home(id, recipe), Home(Guid.NewGuid(), pending)])).Imported);
        var list = await ListAsync("ali");
        Assert.Equal((2, null), (list.Count, list.Single(cup => cup.Id == id).Price));

        Assert.True(await UseAsync(cups => cups.RemoveAsync("ali", id, default)));
        Assert.Equal("One", Assert.Single(await ListAsync("ali")).Place);
        Assert.Single((await _app.MemberAsync("ali")).Cups);
    }

    [Fact]
    public async Task AddOns_StayWithTheCup_AndTheRatingIsForTheDrink()
    {
        var place = await AddPlaceAsync("One");
        var typed = (await LogAsync("ali", place, custom: "Iced oat latte")).Saved!;
        Assert.Equal(("Latte", "Iced,OatMilk"), (typed.Drink, string.Join(',', typed.AddOns)));

        // The same drink ordered in another way takes the place of the first.
        await LogAsync("ali", Cup(place) with { AddOns = [AddOn.Hot, AddOn.ExtraShot] });
        Assert.Equal([AddOn.Hot, AddOn.ExtraShot], Assert.Single(await ListAsync("ali")).AddOns);
        await RefusedAsync(RefusalReason.Invalid, cups => cups.LogAsync("ali", Cup(place) with { AddOns = [AddOn.Hot, AddOn.Iced] }, default));

        // From a phone, add-ons that cannot go together are left out and the cup is kept.
        Assert.Equal(1, (await ImportAsync("ali", [Guest(place) with { AddOns = [AddOn.Hot, AddOn.Iced] }])).Imported);
        Assert.Empty(Assert.Single(await ListAsync("ali")).AddOns);
        // A drink that left the list is found by its name.
        await ImportAsync("ali", [Guest(place) with { DrinkId = Guid.NewGuid(), CustomDrink = "Iced Latte" }]);
        var old = Assert.Single(await ListAsync("ali"));
        Assert.Equal(("Latte", AddOn.Iced), (old.Drink, Assert.Single(old.AddOns)));
        await _app.WorkAsync();
        Assert.Equal(place, Assert.Single((await ForDrinkAsync("iced-oat-latte", new DrinkPlacesQuery("bangsar", null, null)))!.Places).Place.Id);
    }

    [Fact]
    public async Task Recipes_OfADrink_AreRankedByPeopleWhoBrewedThem()
    {
        var (ours, liked, poor, tonic) = (
            await AddRecipeAsync("Our Latte", RecipeStatus.Live),
            await AddRecipeAsync("Slow Latte", RecipeStatus.Live),
            await AddRecipeAsync("Burnt Latte", RecipeStatus.Live),
            await AddRecipeAsync("Cold Brew", RecipeStatus.Live));
        foreach (var person in new[] { "siti", "mei" })
        {
            await AddPersonAsync(person);
        }

        foreach (var person in new[] { "ali", "siti" })
        {
            await BrewAllAsync(person);
        }

        Assert.All(await RecipesAsync(), recipe => Assert.Null(recipe.Rating));
        await BrewAllAsync("mei");

        // Brewing it many times is still one vote.
        await LogAsync("mei", Brew(poor) with { Reaction = Reaction.NotForMe });
        var ranked = await RecipesAsync();
        Assert.Equal([liked, poor, ours], ranked.Select(recipe => recipe.Id));
        Assert.True(ranked[0].Rating > ranked[1].Rating);
        Assert.Equal((3, 3, 0), (ranked[0].Raters, ranked[1].Raters, ranked[2].Raters));
        Assert.Null(ranked[2].Rating);

        async Task BrewAllAsync(string person)
        {
            await LogAsync(person, Brew(liked));
            await LogAsync(person, Brew(poor) with { Reaction = Reaction.NotForMe });
            await LogAsync(person, Brew(tonic) with { Reaction = Reaction.Fine });
        }

        async Task<IReadOnlyList<CoffeeCodex.Application.Recipes.Queries.GetRecipes.RecipeSummaryDto>> RecipesAsync()
        {
            await _app.WorkAsync();
            return (await ForDrinkAsync("latte", new DrinkPlacesQuery(null, null, null)))!.Recipes;
        }
    }

    private static LogCupCommand Brew(Guid recipe) => new(null, null, null, Reaction.Loved, null, false, [], recipe);

    private async Task RefusedAsync<T>(RefusalReason reason, Func<ICupService, Task<T>> action) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<RefusedException>(() => UseAsync(action))).Reason);

    private Task<Guid> AddRecipeAsync(string title, RecipeStatus status) =>
        _app.AddRecipeAsync(title, status, Noon.UtcDateTime);

    private GuestCup Guest(Guid place, Reaction reaction = Reaction.Loved, string? custom = null) =>
        new(Guid.NewGuid(), place, custom is null ? _latte : null, custom, reaction, null, false);

    private Task<ImportCupsResult> ImportAsync(string person, GuestCup[] cups) =>
        UseAsync(service => service.ImportAsync(person, new ImportCupsCommand(cups), default));

    /// <summary>Logs a cup, giving the same answer to every question.</summary>
    private Task<LogCupResult> LogAsync(
        string person,
        Guid place,
        Reaction reaction = Reaction.Loved,
        bool better = false,
        string? custom = null) => LogAsync(person, Cup(place, reaction, custom), better);

    private Task<LogCupResult> LogAsync(string person, LogCupCommand command, bool better = false) => UseAsync(async cups =>
    {
        while (true)
        {
            var result = await cups.LogAsync(person, command, default);
            if (result.CompareWith is not { } other)
            {
                return result;
            }

            command = command with
            {
                Comparisons =
                [
                    .. command.Comparisons!.Take(result.AcceptedComparisons),
                    new ComparisonAnswer(other.Id, better ? ComparisonResult.Better : ComparisonResult.Worse),
                ],
            };
        }
    });

    private Task<LogCupResult> SaveFirstAsync(string person, Guid place) =>
        UseAsync(cups => cups.LogAsync(person, Cup(place) with { SaveFirst = true }, default));

    private Task<LogCupResult?> CompareAsync(string person, Guid cup, IReadOnlyList<ComparisonAnswer> answers) =>
        UseAsync(cups => cups.CompareAsync(person, cup, answers, default));

    private Task<IReadOnlyList<CupDto>> ListAsync(string person) => UseAsync(cups => cups.GetListAsync(person, default));

    /// <summary>What people see once the background work is done.</summary>
    private async Task<IReadOnlyList<PlaceSummaryDto>> SearchAsync(CatalogQuery query)
    {
        await _app.WorkAsync();
        await _app.ReadModels.PublishAsync(default);
        return (await _app.UseAsync((ICatalogSearch search) => search.SearchAsync(query, default))).Places;
    }

    private Task<T> UseAsync<T>(Func<ICupService, Task<T>> use) => _app.UseAsync(use);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
