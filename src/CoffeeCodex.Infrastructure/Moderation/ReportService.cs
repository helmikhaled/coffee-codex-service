using CoffeeCodex.Application;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Moderation;

internal sealed class ReportService(
    Members members,
    Catalogue catalogue,
    Reports reports,
    ModerationLog moderationLog,
    TimeProvider timeProvider) : IReportService
{
    private const int ReportsPerDay = 20;
    private const int ReportsToHide = 3;
    private const int ReasonMaxLength = 300;

    /// <summary>So that nobody can hide a recipe with accounts made for it.</summary>
    private static readonly TimeSpan NewAccount = TimeSpan.FromHours(48);

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public async Task ReportAsync(string subject, ReportCommand command, CancellationToken cancellationToken)
    {
        var note = command.Note?.Trim() is { Length: > 0 } text ? text : null;
        if (!FitsTarget(command.Target, command.Reason) || note?.Length > Report.NoteMaxLength)
        {
            throw new RefusedException(RefusalReason.Invalid, "Choose what is wrong, and keep the note short.");
        }

        if (!await IsPublicAsync(command.Target, command.TargetId, cancellationToken))
        {
            throw new RefusedException(RefusalReason.NotFound, "This is no longer shown.");
        }

        var reporter = await CountAsync(subject, cancellationToken);
        await reports.SaveAsync(
            new Report(
                reporter.Id,
                command.Target,
                command.TargetId,
                command.Reason,
                note,
                reporter.CreatedAt <= UtcNow - NewAccount,
                UtcNow),
            cancellationToken);

        // Only a moderator takes a cafe off the map.
        if (command.Target == ReportTarget.Recipe
            && (await FindAsync(command.Target, command.TargetId, cancellationToken)).Count(report => report.Counts) >= ReportsToHide)
        {
            await catalogue.ChangeRecipeAsync(
                command.TargetId,
                recipe =>
                {
                    var isLive = recipe.Status == RecipeStatus.Live;
                    recipe.Status = isLive ? RecipeStatus.Hidden : recipe.Status;
                    return Task.FromResult(isLive);
                },
                cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ReportedItemDto>> GetOpenAsync(CancellationToken cancellationToken)
    {
        var open = await reports.GetOpenAsync(cancellationToken);
        var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
        var places = await catalogue.Places.RefreshAsync(cancellationToken);
        return open.GroupBy(report => (report.Target, report.TargetId))
            .Select(item =>
            {
                var recipe = item.Key.Target == ReportTarget.Recipe ? recipes.GetValueOrDefault(item.Key.TargetId)?.Value : null;
                var place = item.Key.Target == ReportTarget.Place ? places.GetValueOrDefault(item.Key.TargetId)?.Value : null;
                return recipe?.Status is null or RecipeStatus.Removed && place is null
                    ? null
                    : new ReportedItemDto(
                        item.Key.Target,
                        item.Key.TargetId,
                        recipe?.Title ?? place!.Name,
                        recipe?.Author.Name ?? StartingLists.AreaName(place!.AreaSlug),
                        recipe?.Status == RecipeStatus.Hidden,
                        item.OrderBy(report => report.CreatedAt)
                            .Select(report => new ReportLineDto(report.Reason, report.Note, report.CreatedAt))
                            .ToList());
            })
            .OfType<ReportedItemDto>()
            .OrderByDescending(item => item.IsHidden)
            .ThenByDescending(item => item.Reports.Count)
            .ThenBy(item => item.Reports[0].CreatedAt)
            .ToList();
    }

    public async Task DecideAsync(
        string subject,
        ReportTarget target,
        Guid targetId,
        DecideReportCommand command,
        CancellationToken cancellationToken)
    {
        var reason = command.Reason?.Trim();
        var isRecipe = target == ReportTarget.Recipe;
        if (!Enum.IsDefined(target)
            || !Enum.IsDefined(command.Decision)
            || (isRecipe && command.Decision == ReportDecision.Closed)
            || (isRecipe && command.Decision == ReportDecision.TakeDown && reason is not { Length: > 0 and <= ReasonMaxLength }))
        {
            throw new RefusedException(RefusalReason.Invalid, "Choose what to do, and give the author of a recipe a short reason.");
        }

        var open = await FindAsync(target, targetId, cancellationToken);
        if (open.Count == 0)
        {
            throw new RefusedException(RefusalReason.Changed, "Someone else has already decided.");
        }

        var moderator = (await members.LoadAsync(subject, cancellationToken)).Profile;
        var takeBack = await moderationLog.AddAsync(
            new ModerationLogEntry
            {
                ActorId = moderator.Id,
                Action = command.Decision switch
                {
                    ReportDecision.Keep => "keep_reported",
                    ReportDecision.Closed => "close_reported",
                    _ => "take_down_reported",
                },
                TargetType = isRecipe ? "recipe" : "place",
                TargetId = targetId,
                Note = $"{string.Join(", ", open.Select(report => report.Reason))}. {(isRecipe ? reason : null)}".Trim(),
                CreatedAt = UtcNow,
            },
            cancellationToken);
        try
        {
            if (isRecipe)
            {
                await catalogue.ChangeRecipeAsync(targetId, recipe => Task.FromResult(Decide(recipe, command.Decision, reason)), cancellationToken);
            }
            else if (command.Decision != ReportDecision.Keep)
            {
                await catalogue.ChangePlaceAsync(
                    targetId,
                    place =>
                    {
                        place.Status = command.Decision == ReportDecision.Closed ? PlaceStatus.Closed : PlaceStatus.Hidden;
                        place.UpdatedAt = UtcNow;
                        return Task.FromResult(true);
                    },
                    cancellationToken);
            }
        }
        catch
        {
            await takeBack();
            throw;
        }

        await reports.CloseAsync(open, cancellationToken);
    }

    private static bool Decide(Recipe recipe, ReportDecision decision, string? reason)
    {
        if (recipe.Status is not (RecipeStatus.Live or RecipeStatus.Hidden))
        {
            return false;
        }

        if (decision == ReportDecision.Keep)
        {
            var isHidden = recipe.Status == RecipeStatus.Hidden;
            recipe.Status = RecipeStatus.Live;
            return isHidden;
        }

        recipe.Status = RecipeStatus.Rejected;
        recipe.RejectionReason = reason;
        return true;
    }

    private async Task<List<Report>> FindAsync(ReportTarget target, Guid targetId, CancellationToken cancellationToken) =>
        (await reports.GetOpenAsync(cancellationToken)).FindAll(report => report.Target == target && report.TargetId == targetId);

    private async Task<bool> IsPublicAsync(ReportTarget target, Guid id, CancellationToken cancellationToken) =>
        target == ReportTarget.Recipe
            ? (await catalogue.Recipes.RefreshAsync(cancellationToken)).GetValueOrDefault(id)?.Value.Status == RecipeStatus.Live
            : (await catalogue.Places.RefreshAsync(cancellationToken)).GetValueOrDefault(id)?.Value.Status
                is PlaceStatus.Active or PlaceStatus.Pending;

    private static bool FitsTarget(ReportTarget target, ReportReason reason) => reason switch
    {
        ReportReason.Other or ReportReason.WrongDetails or ReportReason.Offensive => Enum.IsDefined(target),
        ReportReason.Unsafe or ReportReason.Copied => target == ReportTarget.Recipe,
        ReportReason.Closed or ReportReason.Duplicate => target == ReportTarget.Place,
        _ => false,
    };

    /// <summary>Counts toward today's limit, or refuses. Returns the person's profile.</summary>
    private Task<Profile> CountAsync(string subject, CancellationToken cancellationToken) => TableStorage.RetryAsync(
        async () =>
        {
            var member = await members.LoadAsync(subject, cancellationToken);
            var state = member.StateFor(UtcNow);
            if (state.ReportsSent >= ReportsPerDay)
            {
                throw new RefusedException(RefusalReason.DailyLimit, $"You can send {ReportsPerDay} reports a day. Come back tomorrow.");
            }

            await members.SaveAsync(
                member,
                state with { ReportsSent = state.ReportsSent + 1 },
                [],
                cupsChanged: false,
                cancellationToken);
            return member.Profile;
        },
        cancellationToken);
}
