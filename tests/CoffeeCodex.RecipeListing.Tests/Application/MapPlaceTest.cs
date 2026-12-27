using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.RecipeListing.Tests.Application;

public sealed class MapPlaceTest
{
    [Theory]
    [InlineData("Café O'Briens", "cafe obriens")]
    [InlineData("  Kedai--Kopi  成发 ", "kedai kopi 成发")]
    [InlineData("100%", "100")]
    [InlineData(null, "")]
    public void SearchText_UsesOneSpelling(string? text, string expected) =>
        Assert.Equal(expected, SearchText.From(text));

    [Fact]
    public void Slug_IsEmptyWithoutLatinLetters()
    {
        Assert.Equal(string.Empty, SearchText.Slug("成发茶室"));
        Assert.Equal("cafe-1", SearchText.Slug("Café (1)"));
    }

    [Theory]
    [InlineData("Restoran Ali", "mamak", null, PlaceKind.Mamak)]
    [InlineData("Kedai Kopi Seng Huat", null, null, PlaceKind.Kopitiam)]
    [InlineData("Uncle Beans Roasters", null, null, PlaceKind.Specialty)]
    [InlineData("Kiosk 5", null, "ZUS Coffee", PlaceKind.ChainOutlet)]
    [InlineData("Arabican Nights", null, null, PlaceKind.Other)]
    public void From_WorksOutTheKind(string name, string? cuisine, string? brand, PlaceKind expected)
    {
        var tags = new Dictionary<string, string> { ["name"] = name };
        if (cuisine is not null) tags["cuisine"] = cuisine;
        if (brand is not null) tags["brand"] = brand;

        var place = MapPlace.From(new MapElement("node", 1, 3.131, 101.669, null, tags));

        Assert.Equal(expected, place!.Kind);
        Assert.Equal("bangsar", place.AreaSlug);
    }

    [Fact]
    public void From_SkipsPlacesOutsideKlangValleyOrWithoutAName()
    {
        var named = new Dictionary<string, string> { ["name"] = "Kopi" };

        Assert.Null(MapPlace.From(new MapElement("node", 1, 5.41, 100.33, null, named)));
        Assert.Null(MapPlace.From(new MapElement("node", 1, 3.131, 101.669, null, null)));
        Assert.Null(MapPlace.From(new MapElement("way", 1, null, null, null, named)));
    }

    [Fact]
    public void StartingLists_HaveNoRepeatedSlugsAndKnownParents()
    {
        var areas = StartingLists.Areas.Select(area => area.Slug).ToList();
        Assert.Equal(areas.Count, areas.Distinct().Count());
        Assert.All(StartingLists.Areas, area => Assert.True(area.Parent is null || areas.Contains(area.Parent)));
        Assert.Equal(StartingLists.Drinks.Count, StartingLists.Drinks.Select(drink => drink.Slug).Distinct().Count());
        Assert.Equal(StartingLists.Chains.Count, StartingLists.Chains.Select(chain => chain.Slug).Distinct().Count());
    }
}
