namespace CoffeeCodex.Application.Sharing;

/// <param name="IsComplete">False when the scores could not be read, so that only the drink is on it.</param>
public sealed record DrinkCard(byte[] Jpeg, bool IsComplete);

/// <summary>The picture that chat apps show with a link to a drink.</summary>
public interface IDrinkCards
{
    /// <summary>Null for a drink or area that is not on our lists, so that nobody can put their own words on our picture.</summary>
    /// <param name="area">The slug of an area, or "all".</param>
    Task<DrinkCard?> DrawAsync(string drink, string area, bool isMalay, CancellationToken cancellationToken);
}
