namespace CoffeeCodex.Domain.Moderation;

/// <summary>Something that a member thinks is wrong. Kept until a moderator has decided.</summary>
/// <param name="Counts">Whether it counts toward hiding the recipe. A new account's report only goes to the moderators.</param>
public sealed record Report(
    Guid ReporterId,
    ReportTarget Target,
    Guid TargetId,
    ReportReason Reason,
    string? Note,
    bool Counts,
    DateTime CreatedAt)
{
    public const int NoteMaxLength = 300;
}

public enum ReportTarget
{
    Recipe = 0,
    Place = 1,
}

public enum ReportReason
{
    Other = 0,
    WrongDetails = 1,
    Offensive = 2,

    /// <summary>For recipes.</summary>
    Unsafe = 3,
    Copied = 4,

    /// <summary>For places.</summary>
    Closed = 5,
    Duplicate = 6,
}
