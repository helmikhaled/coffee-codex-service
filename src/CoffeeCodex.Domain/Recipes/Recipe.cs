namespace CoffeeCodex.Domain.Recipes;

public sealed class Recipe
{
    public const int TastesLikeMaxLength = 100;
    public const int MaxDrinks = 3;

    public Guid Id { get; init; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public RecipeCategory Category { get; set; }

    public string Slug { get; set; } = string.Empty;

    /// <summary>Page views from before the relaunch.</summary>
    public int BrewCount { get; set; }

    /// <summary>How many times people logged that they brewed it. Kept up to date from their cups.</summary>
    public int HomeBrews { get; set; }

    /// <summary>What people who brewed it give it, or null below 3 people. Kept up to date from their cups.</summary>
    public decimal? CrowdScore { get; set; }

    public int Raters { get; set; }

    public int DisplayOrder { get; init; }

    /// <summary>Null when the author has no account, and empty when they deleted it.</summary>
    public Guid? OwnerProfileId { get; set; }

    /// <summary>A drink people may know, such as one from a chain.</summary>
    public string? TastesLike { get; set; }

    /// <summary>The drinks that it makes, the main one first. When empty, the title says it.</summary>
    public List<Guid> Drinks { get; set; } = [];

    public Guid? RemixOfId { get; init; }

    public RecipeStatus Status { get; set; } = RecipeStatus.Live;

    /// <summary>Why a moderator rejected it, while it is rejected.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>When a moderator last looked at it or changed it.</summary>
    public DateTime? ReviewedAt { get; set; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; set; }

    public Author Author { get; set; } = new(Guid.Empty, string.Empty, null);

    public RecipeBrewSpecs? BrewSpecs { get; set; }

    /// <summary>In order.</summary>
    public List<RecipeIngredient> Ingredients { get; set; } = [];

    /// <summary>In order.</summary>
    public List<string> Steps { get; set; } = [];

    /// <summary>The cover first.</summary>
    public List<RecipeImage> Images { get; set; } = [];

    /// <summary>What everyone still sees while the photos that replace them wait for a moderator. Null when nothing waits.</summary>
    public List<RecipeImage>? EarlierImages { get; set; }

    public List<string> Tags { get; set; } = [];

    /// <summary>Whether it is new, or its author changed it after a moderator last looked.</summary>
    public bool NeedsReview() => Status == RecipeStatus.Pending
        || (Status == RecipeStatus.Live
            && OwnerProfileId is not null
            && UpdatedAt > CreatedAt
            && !(ReviewedAt >= UpdatedAt));

    /// <summary>The photos that everyone may see.</summary>
    public List<RecipeImage> GetShownImages() => EarlierImages ?? Images.FindAll(image => image.IsApproved);

    /// <summary>Every photo that still belongs to the recipe, shown or waiting.</summary>
    public List<RecipeImage> GetAllImages() => Images.Concat(EarlierImages ?? []).DistinctBy(image => image.Id).ToList();

    /// <summary>
    /// Takes new photos. On a live recipe the approved ones that they replace stay until <see cref="ApproveImages"/>.
    /// Photos that are only taken off go at once.
    /// </summary>
    public void ReplaceImages(List<RecipeImage> images)
    {
        var shown = GetShownImages();
        var isWaiting = Status == RecipeStatus.Live
            && images.Exists(image => !image.IsApproved)
            && shown.Exists(image => !images.Exists(other => other.Id == image.Id));
        Images = images;
        EarlierImages = isWaiting ? shown : null;
    }

    public void ApproveImages()
    {
        Images = Images.ConvertAll(image => image with { IsApproved = true });
        EarlierImages = null;
    }
}

/// <summary>For a member, a copy of their name and picture that follows their profile.</summary>
public sealed record Author(Guid Id, string Name, string? AvatarUrl);

public sealed record RecipeIngredient(string Name, decimal QuantityValue, string Unit);

public sealed record RecipeBrewSpecs(
    decimal? CoffeeDoseInGrams,
    decimal? CoffeeYieldInGrams,
    int? MilkInMl,
    int? CupSizeInMl,
    DifficultyLevel Difficulty,
    int TimeInMinutes);

/// <param name="Id">Also the id of the photo, unless it is on another site.</param>
/// <param name="Url"><c>/photos/{id}</c> when the photo is on this API.</param>
/// <param name="IsApproved">A photo that someone adds stays hidden until a moderator has seen it, also on a live recipe.</param>
/// <param name="UploadedBy">The profile that uploaded it, or null when it came with the recipe.</param>
public sealed record RecipeImage(Guid Id, string Url, string? Caption, bool IsApproved, Guid? UploadedBy);
