namespace CoffeeCodex.Application;

public enum RefusalReason
{
    Invalid,
    NotFound,
    DailyLimit,

    /// <summary>Someone else changed it in the meantime.</summary>
    Changed,
}

/// <summary>The request was refused and nothing was saved.</summary>
public sealed class RefusedException(RefusalReason reason, string message) : Exception(message)
{
    public RefusalReason Reason { get; } = reason;
}
