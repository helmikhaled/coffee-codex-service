namespace CoffeeCodex.Domain.Recipes;

public enum RecipeStatus
{
    Live = 1,
    Pending = 2,
    Rejected = 3,

    /// <summary>After enough reports, until a moderator has looked at it.</summary>
    Hidden = 4,

    /// <summary>Its author deleted their account. Nothing they wrote is left.</summary>
    Removed = 5,
}
