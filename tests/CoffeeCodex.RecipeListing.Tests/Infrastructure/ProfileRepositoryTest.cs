using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>What happens when people, or two of their devices, do things at the same moment.</summary>
public sealed class ProfileRepositoryTest : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.StartAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task SimultaneousFirstVisits_ShareOneProfile()
    {
        var profiles = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            UseAsync(service => service.GetOrCreateAsync("auth0|same", "token", false, false, default))));

        Assert.Single(profiles.Select(profile => profile.Id).Distinct());
        Assert.StartsWith("same-name", Assert.Single((await UseAsync(service => service.SearchAsync("SAME", 1, 20, default))).Items).Handle);
        Assert.Single(await _app.Storage.ListAsync(Tables.Lookups, "handle", default));
    }

    [Fact]
    public async Task ANewName_AndANewRole_AtTheSameMoment_BothStay()
    {
        var id = await _app.AddPersonAsync("ali", DateTime.UtcNow);
        await _app.UseAsync(async (IProfileRepository first) =>
        {
            var renamed = (await first.FindByIdAsync(id, default))!;
            await _app.UseAsync(async (IProfileRepository second) =>
            {
                (await second.FindByIdAsync(id, default))!.Role = ProfileRole.Moderator;
                return await second.TrySaveAsync(default);
            });
            renamed.DisplayName = "Ali Baru";
            return await first.TrySaveAsync(default);
        });

        var profile = (await _app.MemberAsync("ali")).Profile;
        Assert.Equal(("Ali Baru", ProfileRole.Moderator), (profile.DisplayName, profile.Role));
    }

    [Fact]
    public async Task ANewHandle_FreesTheOldOne_AndANewNameShowsOnOwnRecipes()
    {
        var id = await _app.AddPersonAsync("ali", DateTime.UtcNow);
        var recipeId = await _app.AddRecipeAsync("Kopi", RecipeStatus.Live, DateTime.UtcNow, ownerId: id);

        await _app.UseAsync(async (IProfileRepository profiles) =>
        {
            var profile = (await profiles.FindByIdAsync(id, default))!;
            (profile.Handle, profile.DisplayName) = ("ali-baru", "Ali Baru");
            return await profiles.TrySaveAsync(default);
        });

        Assert.False(await _app.UseAsync((IProfileRepository profiles) => profiles.IsHandleTakenAsync("ali", default)));
        Assert.True(await _app.UseAsync((IProfileRepository profiles) => profiles.IsHandleTakenAsync("ali-baru", default)));
        var recipe = (await _app.Catalogue.Recipes.GetAsync(default))[recipeId].Value;
        Assert.Equal(("Ali Baru", recipe.CreatedAt), (recipe.Author.Name, recipe.UpdatedAt));
    }

    [Fact]
    public async Task OneConfirmedAddress_IsOnePerson_HoweverTheySignIn()
    {
        var google = await SignInAsync("google-oauth2|1", new("Ali", null, "ali.baba@gmail.com"));
        var code = await SignInAsync("email|1", new("alibaba@gmail.com", null, "alibaba@gmail.com"));
        Assert.Equal((google.Id, "Ali"), (code.Id, code.DisplayName));
        Assert.Equal(ProfileStanding.Counts, code.Standing);

        var stranger = await SignInAsync("auth0|1", new("ali.baba@gmail.com", null));
        Assert.NotEqual(google.Id, stranger.Id);
        Assert.Equal(ProfileStanding.NeedsEmail, stranger.Standing);

        // Confirming it later does not open Ali's account either, and one address counts once.
        stranger = await SignInAsync("auth0|1", new("ali.baba@gmail.com", null, "ali.baba@gmail.com"));
        Assert.NotEqual(google.Id, stranger.Id);
        Assert.Equal(ProfileStanding.NeedsEmail, stranger.Standing);

        // Deleting the account forgets every way to sign in to it, and the address.
        await _app.UseAsync(async (IAccountDeletion deletion) =>
        {
            await deletion.DeleteAsync("email|1", keepRecipes: false, default);
            return true;
        });
        Assert.Empty(await _app.Storage.ListAsync(Tables.Lookups, Members.EmailPartition, default));
        Assert.Single(await _app.Storage.ListAsync(Tables.Lookups, Members.SignInPartition, default));
        Assert.NotEqual(google.Id, (await SignInAsync("google-oauth2|1", new("Ali", null, "ali.baba@gmail.com"))).Id);
    }

    [Fact]
    public async Task SimultaneousFirstVisits_WithTwoWaysToSignIn_ShareOneProfile()
    {
        var profiles = await Task.WhenAll(Enumerable.Range(0, 8).Select(number =>
            SignInAsync($"way|{number % 2}", new("Ali", null, "ali@example.com"))));

        Assert.Single(profiles.Select(profile => profile.Id).Distinct());
        Assert.Single(await _app.Storage.ListAsync(Tables.Lookups, "handle", default));
    }

    [Fact]
    public async Task AFirstVisit_WaitsForAnotherOne_ThatIsStillSavingTheProfile()
    {
        var first = new Profile { Auth0Subject = "way|1", Handle = "ali", DisplayName = "Ali" };
        var email = await _app.UseAsync((IEmailReader emails) => Task.FromResult(emails.Read("ali@example.com")!));
        Assert.True(await _app.UseAsync((IProfileRepository profiles) => profiles.TryTakeEmailAsync(email.Key, first.Id, default)));

        var second = SignInAsync("way|2", new("Ali", null, "ali@example.com"));
        await Task.Delay(250);
        await _app.Storage.SaveAsync(
            Tables.Members,
            Catalogue.Key(first.Id),
            [Change.Add(Members.ProfileKey, first), Change.Add(Members.StateKey, new MemberState())],
            default);

        Assert.Equal(first.Id, (await second).Id);
    }

    [Fact]
    public async Task AFirstVisitThatIsCutOff_DoesNotKeepTheAddress()
    {
        for (var visit = 0; visit < 30; visit++)
        {
            var identity = new IdentityProfile("Ali", null, $"ali{visit}@example.com");
            using var closed = new CancellationTokenSource();
            var cutOff = UseAsync(service => service.GetOrCreateAsync($"way|{visit}", "token", false, true, closed.Token), identity);
            await Task.Delay(visit / 2);
            await closed.CancelAsync();
            await Record.ExceptionAsync(() => cutOff);

            Assert.Equal(ProfileStanding.Counts, (await SignInAsync($"way|{visit}", identity)).Standing);
        }
    }

    [Fact]
    public async Task AnAddressThatIsConfirmedLater_StartsToCount_AndAThrowawayOneDoesNot()
    {
        Assert.Equal(ProfileStanding.NeedsEmail, (await SignInAsync("auth0|1", new("Ali", null))).Standing);
        Assert.Equal(ProfileStanding.Counts, (await SignInAsync("auth0|1", new("Ali", null, "ali@example.com"))).Standing);
        Assert.Equal(
            ProfileStanding.ThrowawayEmail,
            (await SignInAsync("email|2", new("x@mailinator.com", null, "x@mailinator.com"))).Standing);
    }

    private Task<ProfileDto> SignInAsync(string subject, IdentityProfile identity) =>
        UseAsync(service => service.GetOrCreateAsync(subject, "token", false, true, default), identity);

    private Task<T> UseAsync<T>(Func<ProfileService, Task<T>> use, IdentityProfile? identity = null) =>
        _app.UseAsync(async (IProfileRepository profiles) => await _app.UseAsync((IEmailReader emails) => use(new ProfileService(
            profiles,
            new FixedReader(identity ?? new IdentityProfile("Same Name", null)),
            emails,
            new UpdateProfileCommandValidator(),
            TimeProvider.System))));

    private sealed class FixedReader(IdentityProfile identity) : IIdentityProfileReader
    {
        public Task<IdentityProfile?> GetAsync(string accessToken, CancellationToken cancellationToken) =>
            Task.FromResult<IdentityProfile?>(identity);
    }
}
