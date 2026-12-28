using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Application.Recipes;
using CoffeeCodex.Application.Recipes.Queries.GetRecipes;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;
using CoffeeCodex.Shared.Pagination;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.RecipeListing.Tests.Api;

public sealed class ProfileEndpointTest : IDisposable
{
    private const string MemberSubject = "auth0|member";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly AuthenticationApiFactory _factory = new();
    private readonly HttpClient _httpClient;

    public ProfileEndpointTest()
    {
        _httpClient = _factory.CreateClient();
    }

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("GET", "/me")]
    [InlineData("PUT", "/me")]
    [InlineData("DELETE", "/me")]
    [InlineData("POST", "/me/reports")]
    [InlineData("GET", "/mod/reports")]
    [InlineData("POST", "/mod/reports/Recipe/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("GET", "/me/recipes")]
    [InlineData("POST", "/me/recipes")]
    [InlineData("GET", "/me/recipes/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("PUT", "/me/recipes/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("GET", "/mod/recipes")]
    [InlineData("GET", "/mod/young-scores")]
    [InlineData("GET", "/mod/overview/places")]
    [InlineData("GET", "/mod/overview/recipes")]
    [InlineData("GET", "/mod/overview/places/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("PUT", "/mod/places/7f1b1f0e-3f0b-4a55-9d0b-111111111111/status")]
    [InlineData("PUT", "/mod/places/7f1b1f0e-3f0b-4a55-9d0b-111111111111/address")]
    [InlineData("POST", "/mod/places/7f1b1f0e-3f0b-4a55-9d0b-111111111111/address/check")]
    [InlineData("PUT", "/mod/places/7f1b1f0e-3f0b-4a55-9d0b-111111111111/position")]
    [InlineData("PUT", "/mod/places/7f1b1f0e-3f0b-4a55-9d0b-111111111111/different/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("PUT", "/mod/members/7f1b1f0e-3f0b-4a55-9d0b-111111111111/left-out")]
    [InlineData("POST", "/mod/recipes/7f1b1f0e-3f0b-4a55-9d0b-111111111111/review")]
    [InlineData("GET", "/me/cups")]
    [InlineData("POST", "/me/cups")]
    [InlineData("POST", "/me/cups/import")]
    [InlineData("DELETE", "/me/cups/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("PUT", "/me/cups/7f1b1f0e-3f0b-4a55-9d0b-111111111111/price")]
    [InlineData("PUT", "/me/cups/7f1b1f0e-3f0b-4a55-9d0b-111111111111/photo")]
    [InlineData("DELETE", "/me/cups/7f1b1f0e-3f0b-4a55-9d0b-111111111111/photo")]
    [InlineData("POST", "/me/photos")]
    [InlineData("GET", "/me/photos/7f1b1f0e-3f0b-4a55-9d0b-111111111111")]
    [InlineData("GET", "/me/places")]
    [InlineData("POST", "/me/places")]
    [InlineData("POST", "/me/places/from-link")]
    [InlineData("GET", "/admin/users")]
    [InlineData("PUT", "/admin/users/7f1b1f0e-3f0b-4a55-9d0b-111111111111/role")]
    public async Task SignedOut_IsRefused(string method, string path)
    {
        using var response = await SendAsync(new HttpMethod(method), path, subject: null, new { });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMe_OnFirstVisit_CreatesOneMemberProfile()
    {
        _factory.Identity.Profile = new IdentityProfile("Aïsha Binti Ali", "https://example.com/a.png");

        var first = await GetMeAsync(MemberSubject);
        var second = await GetMeAsync(MemberSubject);

        Assert.Equal("Aïsha Binti Ali", first.DisplayName);
        Assert.Equal("aisha-binti-ali", first.Handle);
        Assert.Equal("https://example.com/a.png", first.AvatarUrl);
        Assert.Equal(ProfileRole.Member, first.Role);
        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task DeleteMe_DeletesOnlyTheirOwnAccount()
    {
        var (mine, other) = (await GetMeAsync(MemberSubject), await GetMeAsync("auth0|other"));

        using var response = await SendAsync(HttpMethod.Delete, "/me", MemberSubject, new { });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotEqual(mine.Id, (await GetMeAsync(MemberSubject)).Id);
        Assert.Equal(other.Id, (await GetMeAsync("auth0|other")).Id);
    }

    [Theory]
    [InlineData("places")]
    [InlineData("recipes")]
    public async Task Overview_IsForModeratorsOnly_AndChecksWhatIsAsked(string list)
    {
        await GetMeAsync(MemberSubject);
        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(string.Empty, MemberSubject));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync("?search=kopi&sort=Status&descending=false&attention=true&page=2", AuthTestTokenFactory.AdminSubject));
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync($"/{Guid.NewGuid()}", AuthTestTokenFactory.AdminSubject));
        Assert.Equal(HttpStatusCode.BadRequest, await GetStatusAsync("?sort=Nothing", AuthTestTokenFactory.AdminSubject));
        Assert.Equal(HttpStatusCode.BadRequest, await GetStatusAsync("?sort=99", AuthTestTokenFactory.AdminSubject));

        async Task<HttpStatusCode> GetStatusAsync(string query, string subject)
        {
            using var response = await SendAsync(HttpMethod.Get, $"/mod/overview/{list}{query}", subject);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task PlaceModeration_IsForModeratorsOnly()
    {
        await GetMeAsync(MemberSubject);
        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        Assert.Equal(HttpStatusCode.Forbidden, await HideAsync(MemberSubject));
        Assert.Equal(HttpStatusCode.NotFound, await HideAsync(AuthTestTokenFactory.AdminSubject));

        async Task<HttpStatusCode> HideAsync(string subject)
        {
            using var response = await SendAsync(HttpMethod.Put, $"/mod/places/{Guid.NewGuid()}/status", subject, new { status = "Hidden" });
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task YoungScores_AreForModeratorsOnly()
    {
        var member = await GetMeAsync(MemberSubject);
        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        Assert.Equal(HttpStatusCode.Forbidden, await SendAndGetStatusAsync(HttpMethod.Get, "/mod/young-scores", MemberSubject));
        Assert.Equal(HttpStatusCode.OK, await SendAndGetStatusAsync(HttpMethod.Get, "/mod/young-scores", AuthTestTokenFactory.AdminSubject));

        var leaveOut = $"/mod/members/{member.Id}/left-out";
        Assert.Equal(HttpStatusCode.Forbidden, await SendAndGetStatusAsync(HttpMethod.Put, leaveOut, MemberSubject));
        Assert.Equal(HttpStatusCode.NoContent, await SendAndGetStatusAsync(HttpMethod.Put, leaveOut, AuthTestTokenFactory.AdminSubject));
        Assert.Equal(ProfileStanding.LeftOut, (await GetMeAsync(MemberSubject)).Standing);

        async Task<HttpStatusCode> SendAndGetStatusAsync(HttpMethod method, string path, string subject)
        {
            using var response = await SendAsync(method, path, subject, method == HttpMethod.Get ? null : new { isLeftOut = true });
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task Reports_AreForModeratorsOnly()
    {
        await GetMeAsync(MemberSubject);
        using var asMember = await SendAsync(HttpMethod.Get, "/mod/reports", MemberSubject, null);
        Assert.Equal(HttpStatusCode.Forbidden, asMember.StatusCode);
        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        using var asAdmin = await SendAsync(HttpMethod.Get, "/mod/reports", AuthTestTokenFactory.AdminSubject, null);
        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);

        using var report = await SendAsync(
            HttpMethod.Post,
            "/me/reports",
            MemberSubject,
            new { target = "Place", targetId = Guid.NewGuid(), reason = "Closed" });
        Assert.Equal(HttpStatusCode.NotFound, report.StatusCode);
    }

    [Fact]
    public async Task LogCup_BeforeTheFirstGetMe_CreatesTheProfile()
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "/me/cups",
            MemberSubject,
            new { placeId = Guid.NewGuid(), customDrink = "Kopi", reaction = "Loved" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("This place is not available", await response.Content.ReadAsStringAsync());
        Assert.Equal(MemberSubject, (await Get<Members>().LoadAsync(MemberSubject, default)).Profile.Auth0Subject);
    }

    [Fact]
    public async Task GetMe_WhenNameIsAnEmail_DoesNotPublishIt()
    {
        _factory.Identity.Profile = new IdentityProfile("someone.private@example.com", "https://s.gravatar.com/avatar/0bc83cb571cd1c50ba6f3e8a78ef1346");

        var profile = await GetMeAsync(MemberSubject);

        Assert.Matches("^Taster [1-9][0-9]{3}$", profile.DisplayName);
        Assert.Equal(profile.DisplayName.ToLowerInvariant().Replace(' ', '-'), profile.Handle);
        Assert.Null(profile.AvatarUrl);
    }

    [Fact]
    public async Task GetMe_WhenAuth0CannotBeReached_StillSignsIn()
    {
        _factory.Identity.Profile = null;

        Assert.StartsWith("Taster ", (await GetMeAsync(MemberSubject)).DisplayName);
    }

    [Fact]
    public async Task GetMe_WhenNamesMatch_GivesDifferentHandles()
    {
        var first = await GetMeAsync("auth0|one");
        var second = await GetMeAsync("auth0|two");

        Assert.Equal("test-person", first.Handle);
        Assert.StartsWith("test-person-", second.Handle);
    }

    [Fact]
    public async Task UpdateMe_SavesOwnProfile_AndIgnoresRole()
    {
        await GetMeAsync(MemberSubject);

        using var response = await SendAsync(HttpMethod.Put, "/me", MemberSubject, new
        {
            handle = " Kopi-Fan ",
            displayName = "Kopi Fan",
            isPrivate = true,
            role = "Admin",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await GetMeAsync(MemberSubject);
        Assert.Equal("kopi-fan", profile.Handle);
        Assert.Equal("Kopi Fan", profile.DisplayName);
        Assert.True(profile.IsPrivate);
        Assert.Equal(ProfileRole.Member, profile.Role);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has space")]
    [InlineData("-dash")]
    [InlineData("admin")]
    [InlineData("test-person")]
    [InlineData(null)]
    public async Task UpdateMe_WhenHandleIsInvalidOrTaken_ReturnsBadRequest(string? handle)
    {
        await GetMeAsync("auth0|owner-of-test-person");
        await GetMeAsync(MemberSubject);

        using var response = await SendAsync(HttpMethod.Put, "/me", MemberSubject, new { handle, displayName = "Name" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Handle", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(ProfileRole.Member)]
    [InlineData(ProfileRole.Moderator)]
    public async Task AdminUsers_WhenNotAdmin_IsForbidden(ProfileRole role)
    {
        var profile = await GetMeAsync(MemberSubject);
        var other = await GetMeAsync("auth0|other");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var profiles = scope.ServiceProvider.GetRequiredService<IProfileRepository>();
            (await profiles.FindByIdAsync(profile.Id, default))!.Role = role;
            Assert.True(await profiles.TrySaveAsync(default));
        }

        using var list = await SendAsync(HttpMethod.Get, "/admin/users", MemberSubject);
        using var change = await SendAsync(HttpMethod.Put, $"/admin/users/{other.Id}/role", MemberSubject, new { role = "Admin" });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);
    }

    [Fact]
    public async Task ChangeRole_ByAdmin_AppliesAndIsLogged()
    {
        var admin = await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        var member = await GetMeAsync(MemberSubject);

        using var response = await SendAsync(
            HttpMethod.Put, $"/admin/users/{member.Id}/role", AuthTestTokenFactory.AdminSubject, new { role = "Moderator" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ProfileRole.Moderator, (await GetMeAsync(MemberSubject)).Role);
        var row = Assert.Single(await Get<TableStorage>().ListAsync(Tables.Moderation, $"log_{DateTime.UtcNow:yyyy-MM}", default));
        var entry = TableStorage.ToRow<ModerationLogEntry>(row).Value;
        Assert.Equal(admin.Id, entry.ActorId);
        Assert.Equal(member.Id, entry.TargetId);
        Assert.Equal("Member to Moderator", entry.Note);
    }

    [Fact]
    public async Task ChangeRole_RefusesOwnRole_UnknownPerson_AndUnknownRole()
    {
        var admin = await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        var member = await GetMeAsync(MemberSubject);

        async Task<HttpStatusCode> ChangeAsync(Guid id, object role)
        {
            using var response = await SendAsync(
                HttpMethod.Put, $"/admin/users/{id}/role", AuthTestTokenFactory.AdminSubject, new { role });
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.Conflict, await ChangeAsync(admin.Id, "Member"));
        Assert.Equal(HttpStatusCode.NotFound, await ChangeAsync(Guid.NewGuid(), "Moderator"));
        Assert.Equal(HttpStatusCode.BadRequest, await ChangeAsync(member.Id, "Owner"));
        Assert.Equal(HttpStatusCode.BadRequest, await ChangeAsync(member.Id, 99));
    }

    [Fact]
    public async Task SearchUsers_FindsByNameOrHandle()
    {
        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        _factory.Identity.Profile = new IdentityProfile("Kopi Fan", null);
        await GetMeAsync(MemberSubject);

        using var response = await SendAsync(HttpMethod.Get, "/admin/users?search=KOPI", AuthTestTokenFactory.AdminSubject);
        var people = await response.Content.ReadFromJsonAsync<PagedResponse<ProfileDto>>(Json);

        Assert.Equal("kopi-fan", Assert.Single(people!.Items).Handle);
    }

    [Fact]
    public async Task SearchUsers_ReachesEveryone_PageByPage()
    {
        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        await GetMeAsync(MemberSubject);
        await GetMeAsync("auth0|third");

        async Task<PagedResponse<ProfileDto>> PageAsync(int page)
        {
            using var response = await SendAsync(
                HttpMethod.Get, $"/admin/users?page={page}&pageSize=2", AuthTestTokenFactory.AdminSubject);
            return (await response.Content.ReadFromJsonAsync<PagedResponse<ProfileDto>>(Json))!;
        }

        var (first, second, past) = (await PageAsync(1), await PageAsync(2), await PageAsync(9));
        Assert.Equal((2, 1, 3), (first.Items.Count, second.Items.Count, first.TotalCount));
        Assert.Equal(3, first.Items.Concat(second.Items).Select(person => person.Id).Distinct().Count());
        Assert.Equal((2, second.Items[0].Id), (past.Page, Assert.Single(past.Items).Id));

        using var invalid = await SendAsync(HttpMethod.Get, "/admin/users?page=0", AuthTestTokenFactory.AdminSubject);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task PendingRecipe_IsVisibleOnlyToItsOwner()
    {
        var member = await GetMeAsync(MemberSubject);
        await GetMeAsync("auth0|other");
        var recipeId = Guid.CreateVersion7();
        var recipe = new Recipe
        {
            Id = recipeId,
            Slug = "not-yet",
            Title = "Not yet",
            Description = "Not yet",
            Author = new Author(member.Id, member.DisplayName, null),
            OwnerProfileId = member.Id,
            Status = RecipeStatus.Pending,
        };
        await Get<Catalogue>().SaveAsync(Catalogue.RecipePartition, [Change.Add(Catalogue.Key(recipeId), recipe)], default);
        await Get<Catalogue>().Recipes.RefreshAsync(default);

        async Task<List<OwnRecipeDto>> MineAsync(string subject)
        {
            using var response = await SendAsync(HttpMethod.Get, "/me/recipes", subject);
            return (await response.Content.ReadFromJsonAsync<List<OwnRecipeDto>>(Json))!;
        }

        Assert.Equal(recipeId, Assert.Single(await MineAsync(MemberSubject)).Id);
        Assert.Empty(await MineAsync("auth0|other"));
        using var detail = await _httpClient.GetAsync($"/recipes/{recipeId}");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        var page = await _httpClient.GetFromJsonAsync<PagedResponse<RecipeSummaryDto>>("/recipes?pageSize=50", Json);
        Assert.DoesNotContain(page!.Items, recipe => recipe.Id == recipeId);
    }

    [Fact]
    public async Task ShareRecipe_ThenReview_IsForModeratorsOnly()
    {
        var recipe = new
        {
            title = "Kopi Gula Apong",
            description = "Sweet and smoky.",
            category = "Iced",
            difficulty = "Beginner",
            timeInMinutes = 5,
            ingredients = new[] { new { name = "Kopi", quantityValue = 100, unit = "ml" } },
            steps = new[] { "Stir." },
        };
        using var shared = await SendAsync(HttpMethod.Post, "/me/recipes", MemberSubject, recipe);
        shared.EnsureSuccessStatusCode();

        using var refused = await SendAsync(HttpMethod.Get, "/mod/recipes", MemberSubject);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        await GetMeAsync(AuthTestTokenFactory.AdminSubject);
        using var response = await SendAsync(HttpMethod.Get, "/mod/recipes", AuthTestTokenFactory.AdminSubject);
        var waiting = Assert.Single((await response.Content.ReadFromJsonAsync<List<RecipeForReviewDto>>(Json))!);
        using var forbidden = await SendAsync(
            HttpMethod.Post, $"/mod/recipes/{waiting.Recipe.Id}/review", MemberSubject, new { approve = true, waiting.UpdatedAt });
        using var approved = await SendAsync(
            HttpMethod.Post, $"/mod/recipes/{waiting.Recipe.Id}/review", AuthTestTokenFactory.AdminSubject, new { approve = true, waiting.UpdatedAt });

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        using var detail = await _httpClient.GetAsync($"/recipes/{waiting.Recipe.Id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
    }

    [Fact]
    public async Task UploadPhoto_TakesTheImageItself_AndKeepsItPrivate()
    {
        async Task<HttpResponseMessage> UploadAsync(byte[] content)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/me/photos") { Content = new ByteArrayContent(content) };
            request.Content.Headers.ContentType = new("image/webp");
            request.Headers.Authorization = new("Bearer", AuthTestTokenFactory.CreateToken(subject: MemberSubject));
            return await _httpClient.SendAsync(request);
        }

        using var page = await UploadAsync("<html>not a photo</html>"u8.ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        using var added = await UploadAsync(Infrastructure.PhotoServiceTest.WebP);
        added.EnsureSuccessStatusCode();
        var id = (await added.Content.ReadFromJsonAsync<API.Photos.AddedPhoto>(Json))!.Id;

        using var own = await SendAsync(HttpMethod.Get, $"/me/photos/{id}", MemberSubject);
        Assert.Equal(Infrastructure.PhotoServiceTest.WebP, await own.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/webp", own.Content.Headers.ContentType!.MediaType);
        Assert.True(own.Headers.CacheControl!.NoStore);
        using var open = await _httpClient.GetAsync($"/photos/{id}");
        Assert.Equal(HttpStatusCode.NotFound, open.StatusCode);
    }

    private async Task<ProfileDto> GetMeAsync(string subject)
    {
        using var response = await SendAsync(HttpMethod.Get, "/me", subject);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProfileDto>(Json))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? subject, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (subject is not null)
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", AuthTestTokenFactory.CreateToken(subject: subject));
        }

        if (method != HttpMethod.Get && body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _httpClient.SendAsync(request);
    }

    private T Get<T>()
        where T : notnull => _factory.Services.GetRequiredService<T>();
}
