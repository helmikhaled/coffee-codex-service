using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests;

internal static class RecipeListingTestData
{
    public static readonly Guid EspressoTonicId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid IcedMapleLatteId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    public static readonly Guid MatchaCloudId = Guid.Parse("00000000-0000-0000-0000-000000000003");
    public static readonly Guid AffogatoFloatId = Guid.Parse("00000000-0000-0000-0000-000000000004");

    public static async Task SeedAsync(Catalogue catalogue)
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var authorA = new Author(
            Guid.Parse("00000000-0000-0000-0000-0000000000a1"),
            "Coffee Codex",
            "https://cdn.example.com/authors/coffee-codex.jpg");
        var authorB = new Author(
            Guid.Parse("00000000-0000-0000-0000-0000000000b1"),
            "Guest Barista",
            "https://cdn.example.com/authors/guest-barista.jpg");

        Recipe[] recipes =
        [
            new Recipe
            {
                Id = EspressoTonicId,
                Title = "Espresso Tonic",
                Description = "Bright espresso with tonic water and citrus.",
                Category = RecipeCategory.Citrus,
                Slug = "espresso-tonic",
                Author = authorA,
                BrewCount = 124,
                DisplayOrder = 1,
                BrewSpecs = new(18m, 36m, null, 250, DifficultyLevel.Beginner, 5),
                Ingredients = [new("Espresso", 18m, "g"), new("Tonic Water", 120m, "ml")],
                Steps = ["Fill glass with ice and tonic.", "Pour espresso on top."],
                Images =
                [
                    Image(1, "espresso-tonic-thumb", "Espresso tonic thumbnail"),
                    Image(2, "espresso-tonic-detail", "Espresso tonic detail"),
                ],
                Tags = ["sparkling", "citrus"],
                CreatedAt = now,
                UpdatedAt = now,
            },
            new Recipe
            {
                Id = IcedMapleLatteId,
                Title = "Iced Maple Latte",
                Description = "A cold latte with maple sweetness.",
                Category = RecipeCategory.Iced,
                Slug = "iced-maple-latte",
                Author = authorB,
                BrewCount = 86,
                DisplayOrder = 2,
                BrewSpecs = new(18m, 36m, 180, 300, DifficultyLevel.Intermediate, 6),
                Ingredients = [new("Milk", 180m, "ml"), new("Maple Syrup", 15m, "ml"), new("Matcha Foam", 8m, "g")],
                Steps = ["Add syrup and milk to ice."],
                Images = [Image(3, "iced-maple-latte-thumb", null)],
                Tags = ["iced"],
                CreatedAt = now,
                UpdatedAt = now,
            },
            new Recipe
            {
                Id = MatchaCloudId,
                Title = "Matcha Cloud",
                Description = "A soft iced matcha drink with no espresso.",
                Category = RecipeCategory.Modern,
                Slug = "matcha-cloud",
                Author = authorA,
                BrewCount = 43,
                DisplayOrder = 2,
                BrewSpecs = new(null, null, 150, 300, DifficultyLevel.Beginner, 4),
                Ingredients = [new("Matcha Powder", 4m, "g")],
                Steps = ["Whisk matcha with warm water."],
                Tags = ["matcha"],
                CreatedAt = now,
                UpdatedAt = now,
            },
            new Recipe
            {
                Id = AffogatoFloatId,
                Title = "Affogato Float",
                Description = "Espresso poured over vanilla ice cream.",
                Category = RecipeCategory.Dessert,
                Slug = "affogato-float",
                Author = authorB,
                BrewCount = 65,
                DisplayOrder = 4,
                BrewSpecs = new(18m, 40m, null, 220, DifficultyLevel.Advanced, 7),
                Ingredients = [new("Vanilla Ice Cream", 80m, "g")],
                Images = [Image(4, "affogato-float-thumb", "Affogato float thumbnail")],
                Tags = ["dessert"],
                CreatedAt = now,
                UpdatedAt = now,
            },
        ];
        await catalogue.SaveAsync(
            Catalogue.RecipePartition,
            recipes.Select(recipe => Change.Add(Catalogue.Key(recipe.Id), recipe)).ToList(),
            default);
        await catalogue.Recipes.RefreshAsync(default);
    }

    private static RecipeImage Image(int number, string name, string? caption) => new(
        Guid.Parse($"10000000-0000-0000-0000-00000000000{number}"),
        $"https://cdn.example.com/recipes/{name}.jpg",
        caption,
        IsApproved: true,
        UploadedBy: null);
}
