using System.Net;
using System.Text.Json;

namespace CoffeeCodex.RecipeListing.Tests.Api;

public sealed class CatalogEndpointTest(RecipeListingApiFactory factory) : IClassFixture<RecipeListingApiFactory>
{
    private readonly HttpClient _httpClient = factory.CreateClient();

    [Fact]
    public async Task Search_WhenAnonymous_FindsDrinksAndRecipes()
    {
        using var results = JsonDocument.Parse(await _httpClient.GetStringAsync("/search?q=tonic"));

        Assert.Equal("Espresso Tonic", results.RootElement.GetProperty("drinks")[0].GetProperty("name").GetString());
        Assert.NotEmpty(results.RootElement.GetProperty("recipes").EnumerateArray());
        Assert.Equal(0, results.RootElement.GetProperty("placeTotal").GetInt32());
    }

    [Fact]
    public async Task Areas_WhenAnonymous_AreListedByName()
    {
        using var areas = JsonDocument.Parse(await _httpClient.GetStringAsync("/areas"));

        Assert.Contains(areas.RootElement.EnumerateArray(), area => area.GetProperty("slug").GetString() == "bangsar");
    }

    [Fact]
    public async Task OpenData_NamesItsSource()
    {
        Assert.Contains("OpenStreetMap contributors", await _httpClient.GetStringAsync("/places/open-data"));
    }

    [Fact]
    public async Task Import_WhenAnonymous_IsRefused()
    {
        using var response = await _httpClient.PostAsync("/admin/places/import", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
