namespace CoffeeCodex.Domain.Moderation;

/// <summary>One moderator or admin action. Entries are only ever added.</summary>
public sealed class ModerationLogEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required Guid ActorId { get; init; }

    public required string Action { get; init; }

    public required string TargetType { get; init; }

    public required Guid TargetId { get; init; }

    public string? Note { get; init; }

    public DateTime CreatedAt { get; init; }
}
