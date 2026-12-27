namespace CoffeeCodex.Domain.Photos;

/// <summary>A photo that a member uploaded, for a recipe or a cup.</summary>
/// <param name="UsedBy">The recipe or cup it is on, or null while nothing uses it.</param>
public sealed record Photo(Guid Id, long Size, DateTime CreatedAt, Guid? UsedBy)
{
    public const int MaxBytes = 1_000_000;
}
