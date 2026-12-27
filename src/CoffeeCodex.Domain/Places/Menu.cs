namespace CoffeeCodex.Domain.Places;

/// <summary>The drinks on the menu of a cafe or of a whole chain, ticked by a moderator.</summary>
/// <param name="Source">The page it was read from, if any.</param>
public sealed record Menu(IReadOnlyList<Guid> Drinks, string? Source, DateTime CheckedAt);

/// <summary>What one person says about a drink at a cafe.</summary>
public sealed record DrinkAnswer(Guid PlaceId, Guid DrinkId, bool Serves, DateTime AnsweredAt);

/// <summary>What people tell us about a drink at a cafe, apart from ratings and menus.</summary>
/// <param name="LastHadAt">The last cup that is not private.</param>
/// <param name="HadBy">How many people had it there, without private cups.</param>
/// <param name="SaidYes">How many people say that it is served.</param>
/// <param name="IsGone">People said no after the last cup or yes.</param>
public sealed record DrinkServed(Guid DrinkId, DateTime? LastHadAt, int HadBy, int SaidYes, bool IsGone);
