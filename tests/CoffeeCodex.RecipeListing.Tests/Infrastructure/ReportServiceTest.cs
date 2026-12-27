using CoffeeCodex.Application;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class ReportServiceTest : IAsyncLifetime
{
    private static readonly DateTime LongAgo = DateTime.UtcNow.AddDays(-30);

    private TestApp _app = null!;
    private Guid _author;
    private Guid _recipe;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _author = await _app.AddPersonAsync("author", LongAgo);
        _recipe = await _app.AddRecipeAsync("Dirty Matcha", RecipeStatus.Live, LongAgo, _author);
        await _app.AddPersonAsync("mod", LongAgo, ProfileRole.Moderator);
        foreach (var person in new[] { "ali", "siti", "mei" })
        {
            await _app.AddPersonAsync(person, LongAgo);
        }

        await _app.AddPersonAsync("newcomer", DateTime.UtcNow);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task ThreePeople_HideARecipe_ButNotOnePersonThreeTimes_NorANewAccount()
    {
        await ReportRecipeAsync("ali");
        await ReportRecipeAsync("ali");
        await ReportRecipeAsync("ali", ReportReason.Copied);
        await ReportRecipeAsync("siti");
        await ReportRecipeAsync("newcomer");
        Assert.Equal(RecipeStatus.Live, (await RecipeAsync()).Status);
        Assert.Equal(3, Assert.Single(await OpenAsync()).Reports.Count);

        await ReportRecipeAsync("mei");
        Assert.Equal(RecipeStatus.Hidden, (await RecipeAsync()).Status);
        var item = Assert.Single(await OpenAsync());
        Assert.Equal((true, "Dirty Matcha", 4), (item.IsHidden, item.Name, item.Reports.Count));

        // It is gone for everyone, so it cannot be reported again.
        await RefusedAsync(RefusalReason.NotFound, () => ReportRecipeAsync("mod"));

        await DecideAsync(ReportTarget.Recipe, _recipe, ReportDecision.Keep);
        Assert.Equal(RecipeStatus.Live, (await RecipeAsync()).Status);
        Assert.Empty(await OpenAsync());
        await RefusedAsync(RefusalReason.Changed, () => DecideAsync(ReportTarget.Recipe, _recipe, ReportDecision.Keep));
    }

    [Fact]
    public async Task ARecipeThatIsTakenDown_GoesBackToItsAuthor_WithAReason()
    {
        await ReportRecipeAsync("ali");
        await RefusedAsync(RefusalReason.Invalid, () => DecideAsync(ReportTarget.Recipe, _recipe, ReportDecision.TakeDown));
        await RefusedAsync(RefusalReason.Invalid, () => DecideAsync(ReportTarget.Recipe, _recipe, ReportDecision.Closed));

        await DecideAsync(ReportTarget.Recipe, _recipe, ReportDecision.TakeDown, "Name the source.");
        var recipe = await RecipeAsync();
        Assert.Equal((RecipeStatus.Rejected, "Name the source."), (recipe.Status, recipe.RejectionReason));

        var month = $"log_{DateTime.UtcNow:yyyy-MM}";
        var entry = TableStorage.ToRow<ModerationLogEntry>(Assert.Single(await _app.Storage.ListAsync(Tables.Moderation, month, default))).Value;
        Assert.Equal(("take_down_reported", _recipe, "Unsafe. Name the source."), (entry.Action, entry.TargetId, entry.Note));
    }

    [Fact]
    public async Task ACafe_IsNeverHiddenByReports_ButAModeratorCanCloseIt()
    {
        var place = await _app.AddPlaceAsync("One", LongAgo);
        foreach (var person in new[] { "ali", "siti", "mei" })
        {
            await ReportAsync(person, new ReportCommand(ReportTarget.Place, place, ReportReason.Closed, " Shut since May "));
        }

        Assert.Equal(PlaceStatus.Active, Assert.Single(await _app.PlacesAsync()).Status);
        Assert.Equal("Shut since May", Assert.Single(await OpenAsync()).Reports[0].Note);

        await DecideAsync(ReportTarget.Place, place, ReportDecision.Closed);
        Assert.Equal(PlaceStatus.Closed, Assert.Single(await _app.PlacesAsync()).Status);
    }

    [Fact]
    public async Task OddReports_AndTooManyInADay_AreRefused()
    {
        ReportCommand[] odd =
        [
            new(ReportTarget.Recipe, _recipe, ReportReason.Closed, null),
            new(ReportTarget.Place, _recipe, ReportReason.Unsafe, null),
            new(ReportTarget.Recipe, _recipe, (ReportReason)99, null),
            new((ReportTarget)9, _recipe, ReportReason.Other, null),
            new(ReportTarget.Recipe, _recipe, ReportReason.Other, new string('x', 301)),
        ];
        foreach (var command in odd)
        {
            await RefusedAsync(RefusalReason.Invalid, () => ReportAsync("ali", command));
        }

        await RefusedAsync(RefusalReason.NotFound, () => ReportAsync("ali", new(ReportTarget.Recipe, Guid.NewGuid(), ReportReason.Other, null)));

        for (var i = 0; i < 20; i++)
        {
            await ReportRecipeAsync("ali");
        }

        await RefusedAsync(RefusalReason.DailyLimit, () => ReportRecipeAsync("ali"));
    }

    private Task ReportRecipeAsync(string person, ReportReason reason = ReportReason.Unsafe) =>
        ReportAsync(person, new ReportCommand(ReportTarget.Recipe, _recipe, reason, null));

    private Task ReportAsync(string person, ReportCommand command) => UseAsync(service => service.ReportAsync(person, command, default));

    private Task DecideAsync(ReportTarget target, Guid id, ReportDecision decision, string? reason = null) =>
        UseAsync(service => service.DecideAsync("mod", target, id, new DecideReportCommand(decision, reason), default));

    private Task<IReadOnlyList<ReportedItemDto>> OpenAsync() => _app.UseAsync((IReportService service) => service.GetOpenAsync(default));

    private async Task<Recipe> RecipeAsync() => (await _app.Catalogue.Recipes.RefreshAsync(default))[_recipe].Value;

    private Task UseAsync(Func<IReportService, Task> use) => _app.UseAsync(async (IReportService service) =>
    {
        await use(service);
        return true;
    });

    private static async Task RefusedAsync(RefusalReason reason, Func<Task> action) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<RefusedException>(action)).Reason);
}
