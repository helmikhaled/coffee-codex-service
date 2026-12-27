using System.Text.Json.Serialization;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Domain.Cups;

/// <summary>
/// One logged cup, at a place or brewed at home from a recipe. The latest cup of each place and drink, or recipe, holds that person's score and rank;
/// earlier ones have neither and stay as history.
/// </summary>
public sealed class CheckIn
{
    public const int NoteMaxLength = 280;
    public const int CustomDrinkMaxLength = 60;
    public const int MaxQuickNotes = 4;
    public const decimal MinPrice = 0.5m;
    public const decimal MaxPrice = 200m;

    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Null for a home brew.</summary>
    public Guid? PlaceId { get; init; }

    /// <summary>Set only for a home brew, which has no place or drink.</summary>
    public Guid? RecipeId { get; init; }

    public Guid? DrinkId { get; init; }

    /// <summary>What the person typed when the drink is not on the list.</summary>
    public string? CustomDrink { get; init; }

    /// <summary>How it was ordered, such as iced or with oat milk. The rating is for the drink itself.</summary>
    public IReadOnlyList<AddOn> AddOns { get; init; } = [];

    public Reaction Reaction { get; init; }

    public string? Note { get; init; }

    /// <summary>What the person tasted, in taps. Others only ever see totals.</summary>
    public IReadOnlyList<QuickNote> QuickNotes { get; init; } = [];

    public bool IsPrivate { get; init; }

    /// <summary>What the person paid for the drink alone, in ringgit. Only typical prices are shown to others.</summary>
    public decimal? Price { get; set; }

    public Guid? PhotoId { get; set; }

    /// <summary>The answers that gave the cup its first place on the list.</summary>
    public IReadOnlyList<Comparison> Comparisons { get; init; } = [];

    /// <summary>Follows from the order of the list, so it is not stored.</summary>
    [JsonIgnore]
    public decimal? PersonalScore { get; set; }

    /// <summary>1 is the person's favourite.</summary>
    [JsonIgnore]
    public int? PersonalRank { get; set; }

    public DateTime CreatedAt { get; init; }
}

public enum Reaction
{
    NotForMe = 0,
    Fine = 1,
    Loved = 2,
}

/// <summary>Short and specific, so that whoever made the drink can use it.</summary>
public enum QuickNote
{
    Balanced = 0,
    Smooth = 1,
    Rich = 2,
    Aromatic = 3,
    TooSweet = 4,
    TooBitter = 5,
    TooSour = 6,
    TooStrong = 7,
    TooWeak = 8,
    TooMilky = 9,
    TooHot = 10,
    NotHotEnough = 11,
}

/// <summary>An answer to "which was better?".</summary>
public sealed record Comparison(Guid OtherCheckInId, ComparisonResult Result);

/// <summary>How the new cup compares with the other one.</summary>
public enum ComparisonResult
{
    Worse = 0,
    Tie = 1,
    Better = 2,
}
