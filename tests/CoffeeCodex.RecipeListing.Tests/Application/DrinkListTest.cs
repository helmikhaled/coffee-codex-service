using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.RecipeListing.Tests.Application;

public sealed class DrinkListTest
{
    [Theory]
    [InlineData("iced oat dirty latte", "dirty-latte", AddOn.Iced, AddOn.OatMilk)]
    [InlineData("Dirty Latte with oat milk", "dirty-latte", AddOn.OatMilk)]
    [InlineData("Iced Latte", "latte", AddOn.Iced)]
    [InlineData("Kopi O Kosong Peng", "kopi-o", AddOn.Iced, AddOn.NoSugar)]
    [InlineData("kopi kurang manis", "kopi", AddOn.LessSweet)]
    [InlineData("kopi gula melaka", "kopi", AddOn.GulaMelaka)]
    [InlineData("Salted Caramel Latte", "latte", AddOn.SaltedCaramel)]
    [InlineData("Teh Ais", "teh-tarik", AddOn.Iced)]
    [InlineData("Teh O Ais Limau", "teh-o-limau")]
    [InlineData("Milo Dinosaur", "milo", AddOn.ExtraMilo)]
    [InlineData("boba milk tea", "milk-tea", AddOn.Boba)]
    // Drinks of their own, although an add-on is in the name.
    [InlineData("Iced Caramel Macchiato", "caramel-macchiato", AddOn.Iced)]
    [InlineData("coconut americano", "coconut-americano")]
    [InlineData("iced coconut latte", "latte", AddOn.Iced, AddOn.CoconutMilk)]
    [InlineData("piccolo", "piccolo")]
    [InlineData("Hainan coffee", "hainan-coffee")]
    [InlineData("hot chocolate", "chocolate")]
    [InlineData("ice blended coffee", "coffee-frappe")]
    public void ATypedDrink_IsReadAsTheDrinkAndItsAddOns(string typed, string slug, params AddOn[] addOns)
    {
        var read = StartingLists.Read(typed);

        Assert.Equal(slug, read?.Drink.Slug);
        Assert.Equal(addOns.Order(), read!.Value.AddOns.Order());
    }

    [Theory]
    [InlineData("durian latte bomb")]
    [InlineData("iced")]
    [InlineData("")]
    [InlineData(null)]
    public void AnythingElse_IsNotOnTheList(string? typed) => Assert.Null(StartingLists.Read(typed));

    [Fact]
    public void EveryDrink_HasNamesOfItsOwn_AndADescription()
    {
        var names = StartingLists.AllDrinks
            .SelectMany(drink => drink.Aliases.Prepend(drink.Name).Select(name => SearchText.From(name)).Distinct())
            .ToList();

        Assert.Equal(48, StartingLists.AllDrinks.Count);
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(StartingLists.AllDrinks, drink => Assert.False(string.IsNullOrEmpty(drink.AboutEn) || string.IsNullOrEmpty(drink.AboutMs)));
    }

    [Fact]
    public void AddOns_AreAtMostOneOfEachGroup()
    {
        Assert.True(StartingLists.AreValid([AddOn.Iced, AddOn.OatMilk, AddOn.NoSugar]));
        Assert.False(StartingLists.AreValid([AddOn.Iced, AddOn.Hot]));
        Assert.False(StartingLists.AreValid([AddOn.Iced, AddOn.Iced]));
        Assert.False(StartingLists.AreValid([(AddOn)99]));
        Assert.Equal(Enum.GetValues<AddOn>().Length, StartingLists.AddOns.Count);
    }
}
