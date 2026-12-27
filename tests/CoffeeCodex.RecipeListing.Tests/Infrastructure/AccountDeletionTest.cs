using CoffeeCodex.Application;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Application.Recipes;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Everything of the person goes, and nothing of anyone else.</summary>
public sealed class AccountDeletionTest : IAsyncLifetime
{
    private static readonly DateTime LongAgo = DateTime.UtcNow.AddDays(-30);
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 1, 2, 3];

    private readonly Guid _latte = StartingLists.AllDrinks.Single(drink => drink.Slug == "latte").Id;
    private TestApp _app = null!;
    private Guid _ali;
    private Guid _place;
    private Guid _recipe;
    private Guid _pending;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _ali = await _app.AddPersonAsync("ali", LongAgo);
        await _app.AddPersonAsync("siti", LongAgo);
        await _app.AddPersonAsync("mod", LongAgo, ProfileRole.Moderator);

        _place = (await UseAsync((ICupService cups) => cups.AddPlaceAsync(
            "ali",
            new AddPlaceCommand("Kopi Ali", PlaceKind.Kopitiam, "bangsar", null, null, null, false),
            default))).Added!.Id;
        await _app.Catalogue.ChangePlaceAsync(
            _place,
            place =>
            {
                place.Status = PlaceStatus.Active;
                return Task.FromResult(true);
            },
            default);
        await LogAsync("ali", new LogCupCommand(_place, _latte, null, Reaction.Loved, "Nice", false, []));
        var cup = (await UseAsync((ICupService cups) => cups.GetListAsync("ali", default)))[0];
        await UseAsync((IPhotoService photos) => photos.SetCupPhotoAsync("ali", cup.Id, Jpeg, default));
        await UseAsync(async (IMenuService menus) =>
        {
            await menus.AnswerAsync("ali", new AnswerDrinkCommand(_place, _latte, true), default);
            return true;
        });

        _recipe = await AddRecipeAsync("Ali's Latte");
        await UseAsync(async (IRecipeService recipes) =>
        {
            var waiting = (await recipes.GetQueueAsync(default))[0];
            await recipes.ReviewAsync("mod", _recipe, new ReviewRecipeCommand(true, null, waiting.UpdatedAt), default);
            return true;
        });
        _pending = await AddRecipeAsync("Ali's Secret");
        await LogAsync("siti", new LogCupCommand(null, null, null, Reaction.Loved, null, false, [], _recipe));
        var other = await _app.AddRecipeAsync("Someone Else's", RecipeStatus.Live, LongAgo);
        await UseAsync(async (IReportService reports) =>
        {
            await reports.ReportAsync("ali", new ReportCommand(ReportTarget.Recipe, other, ReportReason.Other, "Hmm"), default);
            return true;
        });
        await _app.WorkAsync();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Delete_LeavesNoTrace_InAnyTableOrFile()
    {
        Assert.Equal(3, (await _app.PhotoFileNamesAsync()).Count);
        Assert.Equal(2, (await LatestAsync()).Count);

        await DeleteAsync(keepRecipes: false);
        await _app.WorkAsync();

        Assert.Empty(await _app.PhotoFileNamesAsync());
        var rows = await AllRowsAsync();
        Assert.DoesNotContain(rows, row => row.Contains("ali", StringComparison.OrdinalIgnoreCase) && !row.Contains("Kopi Ali"));
        Assert.DoesNotContain(rows, row => row.Contains("Hmm"));

        // The random id is left only as the mark of a deleted account, and in what everyone sees as an empty row.
        Assert.Equal(["Moderation/deleted", "ReadModels/member"], rows
            .Where(row => row.Contains(_ali.ToString()))
            .Select(row => string.Join('/', row.Split('/')[..2]))
            .Order());

        var place = Assert.Single(await _app.PlacesAsync());
        Assert.Null(place.CreatedByProfileId);
        Assert.All(place.Served, served => Assert.Equal((0, 0), (served.HadBy, served.SaidYes)));

        // Siti still has the cup that she brewed from the recipe. The recipe itself shows nowhere.
        Assert.Equal("Home brew", Assert.Single(await UseAsync((ICupService cups) => cups.GetListAsync("siti", default))).Drink);
        Assert.Empty(await LatestAsync());
    }

    [Fact]
    public async Task Delete_CanLeaveLiveRecipes_WithoutTheName()
    {
        await DeleteAsync(keepRecipes: true);

        var recipes = await _app.Catalogue.Recipes.RefreshAsync(default);
        var (kept, pending) = (recipes[_recipe].Value, recipes[_pending].Value);
        Assert.Equal((RecipeStatus.Live, "Former member", "Ali's Latte"), (kept.Status, kept.Author.Name, kept.Title));
        Assert.Equal((RecipeStatus.Removed, string.Empty), (pending.Status, pending.Title));
        Assert.Equal(Catalogue.Key(Assert.Single(kept.Images).Id), Assert.Single(await _app.PhotoFileNamesAsync()));
    }

    [Fact]
    public async Task Delete_ThatLeavesARecipe_KeepsThePhotosEveryoneSees_NotTheOnesThatWait()
    {
        var added = await UseAsync((IPhotoService photos) => photos.AddAsync("ali", Jpeg, default));
        var shown = Guid.Empty;
        await _app.Catalogue.ChangeRecipeAsync(
            _recipe,
            recipe =>
            {
                shown = Assert.Single(recipe.Images).Id;
                recipe.ReplaceImages([new(added, $"/photos/{added}", null, false, _ali)]);
                return Task.FromResult(true);
            },
            default);

        await DeleteAsync(keepRecipes: true);

        var kept = (await _app.Catalogue.Recipes.RefreshAsync(default))[_recipe].Value;
        Assert.Null(kept.EarlierImages);
        Assert.Equal((shown, null), (Assert.Single(kept.Images).Id, kept.Images[0].UploadedBy));
        Assert.Equal(Catalogue.Key(shown), Assert.Single(await _app.PhotoFileNamesAsync()));
    }

    [Fact]
    public async Task Delete_AgainOrForAStranger_DoesNothing_AndANewSignInStartsEmpty()
    {
        await DeleteAsync(keepRecipes: false);
        await DeleteAsync(keepRecipes: false);
        await UseAsync(async (IAccountDeletion account) =>
        {
            await account.DeleteAsync("nobody", false, default);
            return true;
        });

        var again = await _app.AddPersonAsync("ali", DateTime.UtcNow);
        Assert.NotEqual(_ali, again);
        Assert.Empty((await _app.MemberAsync("ali")).Cups);
        Assert.NotNull(await _app.MemberAsync("siti"));
    }

    [Fact]
    public async Task Delete_ThatStoppedHalfway_CanBeFinished()
    {
        // As if it had stopped right after the profile was deleted.
        await _app.Storage.SaveAsync(
            Tables.Members,
            Catalogue.Key(_ali),
            [Change.Delete(Members.ProfileKey), Change.Delete(Members.StateKey)],
            default);

        await DeleteAsync(keepRecipes: false);
        Assert.Empty(await _app.Storage.ListAsync(Tables.Members, Catalogue.Key(_ali), default));
        Assert.Null(await _app.Members.FindIdAsync("ali", default));
        Assert.Empty(await _app.PhotoFileNamesAsync());
    }

    [Fact]
    public async Task ACupLoggedAtTheSameMoment_IsNeverLeftBehind()
    {
        await Task.WhenAll(
            DeleteAsync(keepRecipes: false),
            Task.WhenAll(Enumerable.Range(0, 5).Select(async index =>
            {
                try
                {
                    await LogAsync("ali", new LogCupCommand(_place, null, $"Drink {index}", Reaction.Fine, null, false, []));
                }
                catch (RefusedException)
                {
                    // The account was gone first.
                }
            })));

        Assert.Empty(await _app.Storage.ListAsync(Tables.Members, Catalogue.Key(_ali), default));
    }

    [Fact]
    public async Task Restore_OfAnOlderBackup_DoesNotBringThemBack()
    {
        var backup = await _app.Nightly.BackUpAsync(default);
        await DeleteAsync(keepRecipes: false);

        Assert.Equal(0, await _app.Nightly.RestoreAsync(backup, default));
        Assert.Null(await _app.Members.FindIdAsync("ali", default));
        Assert.Empty(await _app.Storage.ListAsync(Tables.Members, Catalogue.Key(_ali), default));
    }

    private Task DeleteAsync(bool keepRecipes) => UseAsync(async (IAccountDeletion account) =>
    {
        await account.DeleteAsync("ali", keepRecipes, default);
        return true;
    });

    private async Task<Guid> AddRecipeAsync(string title)
    {
        var photo = await UseAsync((IPhotoService photos) => photos.AddAsync("ali", Jpeg, default));
        return await UseAsync((IRecipeService recipes) => recipes.CreateAsync(
            "ali",
            new RecipeDraft(
                title,
                "Good",
                RecipeCategory.Classic,
                DifficultyLevel.Beginner,
                5,
                null,
                null,
                null,
                null,
                null,
                null,
                [new DraftIngredient("Milk", 100, "ml")],
                ["Pour"],
                [photo]),
            default));
    }

    private async Task LogAsync(string person, LogCupCommand command)
    {
        while (true)
        {
            var result = await UseAsync((ICupService cups) => cups.LogAsync(person, command, default));
            if (result.CompareWith is not { } other)
            {
                return;
            }

            command = command with
            {
                Comparisons = [.. command.Comparisons!.Take(result.AcceptedComparisons), new ComparisonAnswer(other.Id, ComparisonResult.Worse)],
            };
        }
    }

    private async Task<IReadOnlyList<LatestCupDto>> LatestAsync()
    {
        await _app.WorkAsync();
        return await UseAsync((ICatalogSearch search) => search.GetLatestCupsAsync(default));
    }

    /// <summary>Each row as "table/partition/key/json".</summary>
    private async Task<List<string>> AllRowsAsync()
    {
        var rows = new List<string>();
        foreach (var table in Tables.All)
        {
            await foreach (var row in _app.Storage.Client(table).QueryAsync<Azure.Data.Tables.TableEntity>())
            {
                var json = string.Concat(row.Where(column => column.Key.StartsWith("Json", StringComparison.Ordinal)).Select(column => column.Value));
                rows.Add($"{table}/{row.PartitionKey}/{row.RowKey}/{json}");
            }
        }

        return rows;
    }

    private Task<T> UseAsync<TService, T>(Func<TService, Task<T>> use)
        where TService : notnull => _app.UseAsync(use);
}
