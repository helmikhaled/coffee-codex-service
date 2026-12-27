using CoffeeCodex.Domain.Moderation;

namespace CoffeeCodex.Application.Moderation;

public sealed record ReportCommand(ReportTarget Target, Guid TargetId, ReportReason Reason, string? Note);

public sealed record ReportLineDto(ReportReason Reason, string? Note, DateTime CreatedAt);

/// <summary>Everything reported about one recipe or place. It does not say who reported it.</summary>
/// <param name="Detail">The author of a recipe, or the area of a place.</param>
/// <param name="IsHidden">Enough people reported it to hide it already.</param>
public sealed record ReportedItemDto(
    ReportTarget Target,
    Guid TargetId,
    string Name,
    string Detail,
    bool IsHidden,
    IReadOnlyList<ReportLineDto> Reports);

public enum ReportDecision
{
    /// <summary>Nothing is wrong with it. It shows again if it was hidden.</summary>
    Keep = 0,

    /// <summary>A recipe goes back to its author with a reason. A place is hidden.</summary>
    TakeDown = 1,

    /// <summary>Only for a place.</summary>
    Closed = 2,
}

/// <param name="Reason">For the author of a recipe that is taken down.</param>
public sealed record DecideReportCommand(ReportDecision Decision, string? Reason);

/// <summary>Someone behind a score. It never says which score they gave.</summary>
public sealed record ScorerDto(Guid Id, string Name, DateTime JoinedAt, int Cups);

/// <param name="People">Those who joined in the past 48 hours.</param>
public sealed record YoungScoreDto(
    Guid PlaceId,
    string Place,
    string Area,
    string Drink,
    decimal Rating,
    int Raters,
    IReadOnlyList<ScorerDto> People);

/// <param name="LeftOut">People whose scores a moderator left out.</param>
public sealed record YoungScoresDto(IReadOnlyList<YoungScoreDto> Scores, IReadOnlyList<ScorerDto> LeftOut);

public interface IYoungScores
{
    /// <summary>Scores of which most people joined in the past 48 hours, highest first.</summary>
    Task<YoungScoresDto> GetAsync(CancellationToken cancellationToken);
}

public interface IReportService
{
    /// <summary>Someone who reports the same thing again replaces their earlier report.</summary>
    Task ReportAsync(string subject, ReportCommand command, CancellationToken cancellationToken);

    /// <summary>What waits for a decision, hidden and most reported first.</summary>
    Task<IReadOnlyList<ReportedItemDto>> GetOpenAsync(CancellationToken cancellationToken);

    /// <summary>The caller must already be known to be a moderator.</summary>
    Task DecideAsync(string subject, ReportTarget target, Guid targetId, DecideReportCommand command, CancellationToken cancellationToken);
}
