namespace CoffeeCodex.Domain.Places;

public sealed record Drink(
    Guid Id,
    string Slug,
    string Name,
    DrinkCategory Category,
    string AboutEn,
    string AboutMs,
    string[] Aliases,
    string SearchText);

public enum DrinkCategory
{
    Other = 0,
    EspressoMilk = 1,
    Black = 2,
    Kopitiam = 3,
    Tea = 4,
    Matcha = 5,
}

/// <summary>How a drink was ordered. It stays the same drink.</summary>
public enum AddOn
{
    Iced = 0,
    Hot = 1,
    LessSweet = 2,
    NoSugar = 3,
    ExtraShot = 4,
    OatMilk = 5,
    SoyMilk = 6,
    AlmondMilk = 7,
    CoconutMilk = 8,
    SaltedCaramel = 9,
    Caramel = 10,
    Vanilla = 11,
    Hazelnut = 12,
    Pistachio = 13,
    GulaMelaka = 14,
    Boba = 15,
    ExtraMilo = 16,
}

/// <summary>A cup has at most one add-on of each group.</summary>
public enum AddOnGroup
{
    Temperature = 0,
    Sweetness = 1,
    Shot = 2,
    Milk = 3,
    Flavour = 4,
    Topping = 5,
}
