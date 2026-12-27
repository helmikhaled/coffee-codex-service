using System.Net;
using SkiaSharp;

namespace CoffeeCodex.RecipeListing.Tests.Api;

public sealed class ShareEndpointTest(RecipeListingApiFactory factory) : IClassFixture<RecipeListingApiFactory>
{
    private readonly HttpClient _httpClient = factory.CreateClient();

    [Theory]
    [InlineData("/share/en/drinks/americano/bangsar.jpg")]
    [InlineData("/share/ms/drinks/caramel-macchiato/bandar-baru-bangi.jpg")]
    [InlineData("/share/en/drinks/kopi-o/all.jpg")]
    public async Task Picture_IsSmallEnoughForChatApps(string address)
    {
        using var response = await _httpClient.GetAsync(address);

        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromHours(1), response.Headers.CacheControl?.MaxAge);
        var picture = await response.Content.ReadAsByteArrayAsync();
        Assert.InRange(picture.Length, 10_000, 300_000);
        using var bitmap = SKBitmap.Decode(picture);
        Assert.Equal((1200, 630), (bitmap.Width, bitmap.Height));
    }

    [Theory]
    [InlineData("/share/en/drinks/buy-now/bangsar.jpg")]
    [InlineData("/share/en/drinks/americano/buy-now.jpg")]
    [InlineData("/share/fr/drinks/americano/bangsar.jpg")]
    public async Task Picture_WithOtherWords_IsNotDrawn(string address)
    {
        using var response = await _httpClient.GetAsync(address);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void EveryDrink_HasABackground()
    {
        var pictures = typeof(CoffeeCodex.Infrastructure.DependencyInjection).Assembly.GetManifestResourceNames();

        Assert.All(
            CoffeeCodex.Application.Places.StartingLists.AllDrinks,
            drink => Assert.Contains($"share/{drink.Slug}.webp", pictures));
    }
}
