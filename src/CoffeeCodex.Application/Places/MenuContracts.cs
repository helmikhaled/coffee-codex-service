namespace CoffeeCodex.Application.Places;

/// <param name="Id">The cafe, or the chain.</param>
/// <param name="Outlets">How many cafes the menu is for.</param>
/// <param name="CheckedAt">Null when we do not know the menu.</param>
public sealed record MenuDto(
    Guid Id,
    string Name,
    bool IsChain,
    int Outlets,
    IReadOnlyList<Guid> Drinks,
    string? Source,
    DateTime? CheckedAt);

public sealed record SaveMenuCommand(IReadOnlyList<Guid>? Drinks, string? Source);

public sealed record AnswerDrinkCommand(Guid PlaceId, Guid DrinkId, bool Serves);

public interface IMenuService
{
    /// <summary>Every chain, the ones with most cafes first, then cafes with a menu of their own.</summary>
    Task<IReadOnlyList<MenuDto>> GetAllAsync(CancellationToken cancellationToken);

    Task SaveAsync(string subject, Guid id, SaveMenuCommand command, CancellationToken cancellationToken);

    /// <summary>Saves whether the person says that a cafe serves a drink, in place of what they said before.</summary>
    Task AnswerAsync(string subject, AnswerDrinkCommand command, CancellationToken cancellationToken);
}
