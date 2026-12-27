using CoffeeCodex.Application;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Application.Recipes;
using CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Sharing, editing and reviewing recipes.</summary>
public sealed class RecipeServiceTest : IAsyncLifetime
{
    private static readonly RecipeDraft Draft = new(
        " Kopi Gula Apong ",
        "Sweet and smoky.",
        RecipeCategory.Iced,
        DifficultyLevel.Beginner,
        5,
        18m,
        null,
        120,
        null,
        " ",
        null,
        [new("Kopi", 100, "ml"), new("Gula apong", 1.5m, " tbsp ")],
        ["Stir.", "Pour over ice."]);

    private readonly StepClock _clock = new();
    private TestApp _app = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync(_clock);
        await _app.AddPersonAsync("ali", _clock.Now.UtcDateTime);
        await _app.AddPersonAsync("siti", _clock.Now.UtcDateTime);
        await _app.AddPersonAsync("mod", _clock.Now.UtcDateTime, ProfileRole.Moderator);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task NewRecipe_IsOnlyForItsAuthorAndModerators_UntilApproved()
    {
        var id = await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));

        Assert.Null(await PublicAsync(id));
        Assert.Null(await UseAsync(recipes => recipes.GetForEditAsync("siti", id, default)));
        Assert.Empty(await UseAsync(recipes => recipes.GetOwnAsync("siti", default)));
        Assert.Equal(RecipeStatus.Pending, Assert.Single(await UseAsync(recipes => recipes.GetOwnAsync("ali", default))).Status);
        Assert.NotNull(await UseAsync(recipes => recipes.GetForEditAsync("mod", id, default)));

        await ReviewAsync(id, approve: true);
        var live = (await PublicAsync(id))!;
        Assert.Equal(("Kopi Gula Apong", "ali", null), (live.Title, live.Author.Name, live.TastesLike));
        Assert.Equal(["Kopi", "Gula apong"], live.Ingredients.Select(item => item.Name));
        Assert.Equal("tbsp", live.Ingredients[1].Unit);
        Assert.Equal(["Stir.", "Pour over ice."], live.Steps.Select(step => step.Instruction));
        Assert.Empty(await QueueAsync());
    }

    [Fact]
    public async Task ARecipe_IsUnderTheDrinksItsAuthorChose_OrElseTheOneInItsTitle()
    {
        Guid[] chosen = [StartingLists.IdFor("drink", "espresso"), StartingLists.IdFor("drink", "espresso-tonic")];
        var id = await UseAsync(recipes => recipes.CreateAsync("ali", Draft with { Drinks = chosen }, default));
        await ReviewAsync(id, approve: true);
        Assert.Equal(["Espresso", "Espresso Tonic"], await DrinksAsync(id));

        await EditAsync("ali", id, Draft);
        Assert.Equal(["Espresso", "Espresso Tonic"], await DrinksAsync(id));
        await EditAsync("ali", id, Draft with { Drinks = [] });
        Assert.Equal(["Kopi"], await DrinksAsync(id));
        await EditAsync("ali", id, Draft with { Title = "Espresso Bomb", Drinks = [], Ingredients = [new("Tonic water", 120, "ml")] });
        Assert.Equal(["Espresso Tonic"], await DrinksAsync(id));

        await RefusedAsync(RefusalReason.Invalid, () => EditAsync("ali", id, Draft with { Drinks = [Guid.NewGuid()] }));
        await RefusedAsync(RefusalReason.Invalid, () => EditAsync("ali", id, Draft with { Drinks = [chosen[0], chosen[0]] }));

        async Task<IEnumerable<string>> DrinksAsync(Guid recipe) => (await PublicAsync(recipe))!.Drinks.Select(drink => drink.Name);
    }

    [Fact]
    public async Task RejectedRecipe_ShowsTheReason_AndComesBackWhenItsAuthorFixesIt()
    {
        var id = await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));
        await RefusedAsync(RefusalReason.Invalid, () => ReviewAsync(id, approve: false, reason: " "));
        await ReviewAsync(id, approve: false, reason: "How long do you stir?");

        Assert.Equal(
            "How long do you stir?",
            Assert.Single(await UseAsync(recipes => recipes.GetOwnAsync("ali", default))).RejectionReason);
        Assert.Empty(await QueueAsync());

        await EditAsync("ali", id, Draft with { Steps = ["Stir for a minute."] });
        var waiting = Assert.Single(await QueueAsync());
        Assert.Equal((RecipeStatus.Pending, null), (waiting.Status, waiting.RejectionReason));
        Assert.Equal("Stir for a minute.", Assert.Single(waiting.Recipe.Steps).Instruction);
    }

    [Fact]
    public async Task LiveRecipe_EditedByItsAuthor_StaysLive_AndIsLookedAtOnce()
    {
        var id = await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));
        await ReviewAsync(id, approve: true);

        await RefusedAsync(RefusalReason.NotFound, () => EditAsync("siti", id, Draft));
        await EditAsync("ali", id, Draft with { Title = "Better" });
        Assert.Equal("Better", (await PublicAsync(id))!.Title);
        Assert.Equal(RecipeStatus.Live, Assert.Single(await QueueAsync()).Status);
        await ReviewAsync(id, approve: true);
        Assert.Empty(await QueueAsync());

        await EditAsync("mod", id, Draft with { Title = "Best" });
        Assert.Equal("Best", (await PublicAsync(id))!.Title);
        Assert.Empty(await QueueAsync());
        Assert.Equal("ali", (await PublicAsync(id))!.Author.Name);

        Assert.Equal(["edit_recipe", "approve_recipe", "approve_recipe"], await LogAsync());
    }

    [Fact]
    public async Task Review_OfTextThatChangedInTheMeantime_IsRefused()
    {
        var id = await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));
        var seen = Assert.Single(await QueueAsync()).UpdatedAt;
        await EditAsync("ali", id, Draft with { Title = "Something else" });

        await RefusedAsync(
            RefusalReason.Changed,
            () => UseAsync(async recipes =>
            {
                await recipes.ReviewAsync("mod", id, new(true, null, seen), default);
                return true;
            }));
        Assert.Null(await PublicAsync(id));
        Assert.Empty(await LogAsync());
    }

    [Fact]
    public async Task Review_ByTwoAtOnce_IsLoggedForEachThatCounted()
    {
        var id = await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));
        await Task.WhenAll(ReviewAsync(id, approve: true), ReviewAsync(id, approve: true));

        Assert.NotNull(await PublicAsync(id));
        Assert.Equal(2, (await LogAsync()).Count);
    }

    [Fact]
    public async Task Create_StopsAtFiveADay_EvenAtTheSameMoment_AndRefusesIncompleteRecipes()
    {
        RecipeDraft[] incomplete =
        [
            Draft with { Title = " " },
            Draft with { Steps = [] },
            Draft with { Steps = [null] },
            Draft with { Ingredients = null },
            Draft with { Ingredients = [new("Kopi", 0, "ml")] },
            Draft with { TimeInMinutes = 0 },
            Draft with { Category = (RecipeCategory)99 },
            Draft with { MilkInMl = -1 },
            Draft with { RemixOfId = Guid.NewGuid() },
        ];
        foreach (var draft in incomplete)
        {
            await RefusedAsync(RefusalReason.Invalid, () => UseAsync(recipes => recipes.CreateAsync("ali", draft, default)));
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 7).Select(async _ =>
        {
            try
            {
                await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));
                return true;
            }
            catch (RefusedException exception) when (exception.Reason == RefusalReason.DailyLimit)
            {
                return false;
            }
        }));
        Assert.Equal(5, results.Count(added => added));

        var recipes = (await _app.Catalogue.Recipes.RefreshAsync(default)).Values.Select(row => row.Value).ToList();
        Assert.Equal((5, 5), (recipes.DistinctBy(recipe => recipe.Slug).Count(), recipes.DistinctBy(recipe => recipe.DisplayOrder).Count()));
    }

    [Fact]
    public async Task Remix_LinksToTheOriginal_WhileThatIsLive()
    {
        var original = await UseAsync(recipes => recipes.CreateAsync("ali", Draft, default));
        await ReviewAsync(original, approve: true);
        var remix = await UseAsync(recipes => recipes.CreateAsync("siti", Draft with { Title = "Mine", RemixOfId = original }, default));
        await ReviewAsync(remix, approve: true);
        Assert.Equal((original, "Kopi Gula Apong"), ((await PublicAsync(remix))!.RemixOf!.Id, (await PublicAsync(remix))!.RemixOf!.Title));

        await ReviewAsync(original, approve: false, reason: "Copied.");
        Assert.Null((await PublicAsync(remix))!.RemixOf);
        Assert.Null(await PublicAsync(original));
    }

    [Fact]
    public async Task RecipePhotos_ShowToEveryoneOnlyOnceApproved_AndKeepTheirOrder()
    {
        var (first, second, third) = (await UploadAsync("ali"), await UploadAsync("ali"), await UploadAsync("ali"));
        await RefusedAsync(RefusalReason.Invalid, () => CreateAsync("siti", first));
        await RefusedAsync(RefusalReason.Invalid, () => CreateAsync("ali", first, first));
        var extra = await UploadAsync("ali");
        await RefusedAsync(RefusalReason.Invalid, () => CreateAsync("ali", first, second, third, extra));

        var id = await CreateAsync("ali", first, second);
        await RefusedAsync(RefusalReason.Invalid, () => CreateAsync("ali", first));
        Assert.Null(await SeeAsync(null, first));
        Assert.Null(await SeeAsync("siti", first));
        Assert.NotNull(await SeeAsync("ali", first));
        Assert.NotNull(await SeeAsync("mod", first));
        Assert.Null(await SeeAsync("mod", third));

        await ReviewAsync(id, approve: true);
        Assert.Equal("image/webp", (await SeeAsync(null, first))!.ContentType);

        // A new cover on a live recipe waits, while the approved photos stay.
        await EditAsync("ali", id, Draft with { Photos = [third, second, first] });
        Assert.Equal([$"/photos/{second}", $"/photos/{first}"], (await PublicAsync(id))!.Images.Select(image => image.Url));
        Assert.Null(await SeeAsync(null, third));
        Assert.Equal([third, second, first], Assert.Single(await QueueAsync()).Recipe.Images.Select(image => image.Id));
        await ReviewAsync(id, approve: true);
        Assert.Equal([third, second, first], (await PublicAsync(id))!.Images.Select(image => image.Id));

        // Saying nothing about photos keeps them, and a removed one is deleted.
        await EditAsync("ali", id, Draft);
        await EditAsync("ali", id, Draft with { Photos = [first, third] });
        Assert.Equal([1, 2], (await PublicAsync(id))!.Images.Select(image => image.Position));
        Assert.Null(await SeeAsync("ali", second));

        // The author sees what a moderator added, so that saving the form keeps it.
        var added = await UploadAsync("mod");
        await EditAsync("mod", id, Draft with { Photos = [first, added] });
        Assert.NotNull(await SeeAsync("ali", added));
        Assert.NotNull(await SeeAsync(null, added));

        await ReviewAsync(id, approve: false, reason: "Copied.");
        Assert.Null(await SeeAsync(null, first));
        await EditAsync("ali", id, Draft with { Photos = [] });
        Assert.Equal([$"{extra}"], await _app.PhotoFileNamesAsync());
    }

    private Task<Guid> CreateAsync(string person, params Guid[] photos) =>
        UseAsync(recipes => recipes.CreateAsync(person, Draft with { Photos = photos }, default));

    private Task<Guid> UploadAsync(string person) =>
        _app.UseAsync((IPhotoService photos) => photos.AddAsync(person, PhotoServiceTest.WebP, default));

    /// <summary>Nobody signed in when the person is null.</summary>
    private Task<PhotoContent?> SeeAsync(string? person, Guid id) => _app.UseAsync((IPhotoService photos) =>
        person is null ? photos.GetPublicAsync(id, default) : photos.GetForMemberAsync(person, id, default));

    /// <summary>The latest first.</summary>
    private async Task<List<string>> LogAsync() =>
        (await _app.Storage.ListAsync(Tables.Moderation, "log_2026-12", default))
            .ConvertAll(row => TableStorage.ToRow<ModerationLogEntry>(row).Value.Action);

    private async Task ReviewAsync(Guid id, bool approve, string? reason = null)
    {
        var updatedAt = (await UseAsync(recipes => recipes.GetForEditAsync("mod", id, default)))!.UpdatedAt;
        await UseAsync(async recipes =>
        {
            await recipes.ReviewAsync("mod", id, new(approve, reason, updatedAt), default);
            return true;
        });
    }

    private Task EditAsync(string person, Guid id, RecipeDraft draft) => UseAsync(async recipes =>
    {
        await recipes.EditAsync(person, id, draft, default);
        return true;
    });

    private Task<IReadOnlyList<RecipeForReviewDto>> QueueAsync() => UseAsync(recipes => recipes.GetQueueAsync(default));

    private Task<RecipeDetailDto?> PublicAsync(Guid id) =>
        _app.UseAsync((IRecipeDetailReader recipes) => recipes.GetRecipeDetailAsync(new(id)));

    private static async Task RefusedAsync(RefusalReason reason, Func<Task> action) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<RefusedException>(action)).Reason);

    private Task<T> UseAsync<T>(Func<IRecipeService, Task<T>> action) => _app.UseAsync(action);

    /// <summary>A minute passes between any two looks at the clock.</summary>
    private sealed class StepClock : TimeProvider
    {
        private int _minutes;

        public DateTimeOffset Now { get; } = new(2026, 12, 26, 4, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now.AddMinutes(Interlocked.Increment(ref _minutes));
    }
}
