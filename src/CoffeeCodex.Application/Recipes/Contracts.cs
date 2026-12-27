using CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;
using CoffeeCodex.Domain.Recipes;

namespace CoffeeCodex.Application.Recipes;

public sealed record DraftIngredient(string? Name, decimal QuantityValue, string? Unit);

/// <summary>What an author writes.</summary>
/// <param name="RemixOfId">Used only when the recipe is new.</param>
/// <param name="Photos">Ids of photos already on the recipe and of new uploads, the cover first. Null leaves them as they are.</param>
/// <param name="Drinks">Up to 3 drinks that it makes, the main one first. None means that the title says it. Null leaves them as they are.</param>
public sealed record RecipeDraft(
    string? Title,
    string? Description,
    RecipeCategory Category,
    DifficultyLevel Difficulty,
    int TimeInMinutes,
    decimal? CoffeeDoseInGrams,
    decimal? CoffeeYieldInGrams,
    int? MilkInMl,
    int? CupSizeInMl,
    string? TastesLike,
    Guid? RemixOfId,
    IReadOnlyList<DraftIngredient>? Ingredients,
    IReadOnlyList<string?>? Steps,
    IReadOnlyList<Guid>? Photos = null,
    IReadOnlyList<Guid>? Drinks = null);

/// <summary>One of the person's own recipes, whatever its status.</summary>
public sealed record OwnRecipeDto(
    Guid Id,
    string Title,
    RecipeCategory Category,
    string? ThumbnailUrl,
    RecipeStatus Status,
    string? RejectionReason);

/// <param name="UpdatedAt">Sent back with a decision, so nobody approves text they have not seen.</param>
public sealed record RecipeForReviewDto(
    RecipeDetailDto Recipe,
    RecipeStatus Status,
    string? RejectionReason,
    DateTime UpdatedAt);

public sealed record ReviewRecipeCommand(bool Approve, string? Reason, DateTime UpdatedAt);

/// <summary>Recipes that members write, and their review by moderators.</summary>
public interface IRecipeService
{
    Task<IReadOnlyList<OwnRecipeDto>> GetOwnAsync(string subject, CancellationToken cancellationToken);

    /// <summary>For the author or a moderator, whatever the status. Null when it is neither's to see.</summary>
    Task<RecipeForReviewDto?> GetForEditAsync(string subject, Guid id, CancellationToken cancellationToken);

    /// <summary>The new recipe waits for a moderator. Returns its id.</summary>
    Task<Guid> CreateAsync(string subject, RecipeDraft draft, CancellationToken cancellationToken);

    /// <summary>A live recipe stays live; any other goes back to the moderators.</summary>
    Task EditAsync(string subject, Guid id, RecipeDraft draft, CancellationToken cancellationToken);

    /// <summary>Recipes that wait for a decision, and live ones that their author changed since the last look.</summary>
    Task<IReadOnlyList<RecipeForReviewDto>> GetQueueAsync(CancellationToken cancellationToken);

    /// <summary>The caller must already be known to be a moderator.</summary>
    Task ReviewAsync(string subject, Guid id, ReviewRecipeCommand command, CancellationToken cancellationToken);
}
