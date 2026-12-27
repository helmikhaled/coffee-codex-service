using CoffeeCodex.Application;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Recipes;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Moderation;
using CoffeeCodex.Infrastructure.Photos;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Recipes;

internal sealed class RecipeService(
    Members members,
    Catalogue catalogue,
    ModerationLog moderationLog,
    PhotoFiles photoFiles,
    TimeProvider timeProvider) : IRecipeService
{
    private const int RecipesPerDay = 5;
    private const int QueueLimit = 50;
    private const int MaxLines = 30;
    private const int ReasonMaxLength = 300;
    private const int MaxPhotos = 3;

    private const string LogTarget = "recipe";
    private const string ApproveAction = "approve_recipe";
    private const string RejectAction = "reject_recipe";
    private const string EditAction = "edit_recipe";

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<OwnRecipeDto>> GetOwnAsync(string subject, CancellationToken cancellationToken)
    {
        if (await members.FindIdAsync(subject, cancellationToken) is not { } owner)
        {
            return [];
        }

        return (await catalogue.Recipes.RefreshAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(recipe => recipe.OwnerProfileId == owner)
            .OrderByDescending(recipe => recipe.CreatedAt)
            .ThenBy(recipe => recipe.Id)
            .Select(recipe => new OwnRecipeDto(
                recipe.Id,
                recipe.Title,
                recipe.Category,
                recipe.Images.FirstOrDefault()?.Url,
                recipe.Status,
                recipe.RejectionReason))
            .ToList();
    }

    public async Task<RecipeForReviewDto?> GetForEditAsync(string subject, Guid id, CancellationToken cancellationToken)
    {
        if (await members.FindIdAsync(subject, cancellationToken) is not { } editorId
            || await members.LoadAsync(editorId, cancellationToken) is not { } editor)
        {
            return null;
        }

        var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
        return recipes.GetValueOrDefault(id)?.Value is { } recipe && MayEdit(editor.Profile, recipe)
            ? ToReview(recipe, recipes)
            : null;
    }

    public async Task<Guid> CreateAsync(string subject, RecipeDraft draft, CancellationToken cancellationToken)
    {
        draft = Check(draft);
        if (draft.RemixOfId is { } originalId
            && (await catalogue.Recipes.RefreshAsync(cancellationToken)).GetValueOrDefault(originalId)?.Value.Status != RecipeStatus.Live)
        {
            throw new RefusedException(RefusalReason.Invalid, "The recipe you remixed is no longer available.");
        }

        var id = Guid.CreateVersion7();
        var createdAt = UtcNow;
        var owner = await UsePhotosAsync(subject, id, null, draft.Photos, cancellationToken);
        await TableStorage.RetryAsync(
            async () =>
            {
                var guard = await catalogue.GuardAsync(Catalogue.RecipePartition, cancellationToken);
                var recipes = (await catalogue.Recipes.RefreshAsync(cancellationToken)).Values.Select(row => row.Value).ToList();
                var name = SearchText.Slug(draft.Title!);
                var slug = name.Length > 0 ? name : "recipe";
                var added = new Recipe
                {
                    Id = id,
                    Slug = recipes.Exists(recipe => recipe.Slug == slug) ? $"{slug}-{Guid.NewGuid().ToString("N")[..6]}" : slug,
                    OwnerProfileId = owner.Id,
                    Author = new Author(owner.Id, owner.DisplayName, owner.AvatarUrl),
                    Status = RecipeStatus.Pending,
                    RemixOfId = draft.RemixOfId,
                    DisplayOrder = recipes.Select(recipe => recipe.DisplayOrder).DefaultIfEmpty().Max() + 1,
                    CreatedAt = createdAt,
                    UpdatedAt = createdAt,
                };
                Apply(draft, added, owner);
                await catalogue.SaveAsync(
                    Catalogue.RecipePartition,
                    [guard, Change.Add(Catalogue.Key(id), added)],
                    cancellationToken);
                return true;
            },
            cancellationToken);
        await catalogue.Recipes.RefreshAsync(cancellationToken);
        return id;
    }

    public async Task EditAsync(string subject, Guid id, RecipeDraft draft, CancellationToken cancellationToken)
    {
        draft = Check(draft);
        var current = (await catalogue.Recipes.RefreshAsync(cancellationToken)).GetValueOrDefault(id)?.Value;
        var editor = (await members.LoadAsync(subject, cancellationToken)).Profile;
        if (current is null || !MayEdit(editor, current))
        {
            throw new RefusedException(RefusalReason.NotFound, "This recipe was not found.");
        }

        await UsePhotosAsync(subject, id, current, draft.Photos, cancellationToken);
        var updatedAt = UtcNow;
        var isModerating = current.OwnerProfileId != editor.Id;

        // The log has the same moment as the edit, so it does not come back to the queue.
        var takeBack = isModerating
            ? await LogAsync(editor, EditAction, id, null, updatedAt, cancellationToken)
            : () => Task.CompletedTask;
        List<RecipeImage> removed = [];
        try
        {
            await catalogue.ChangeRecipeAsync(
                id,
                recipe =>
                {
                    var before = recipe.GetAllImages();
                    Apply(draft, recipe, editor);
                    removed = FindRemoved(before, recipe);
                    recipe.UpdatedAt = updatedAt;
                    if (isModerating)
                    {
                        recipe.ReviewedAt = updatedAt;
                    }
                    else if (recipe.Status != RecipeStatus.Live)
                    {
                        recipe.Status = RecipeStatus.Pending;
                        recipe.RejectionReason = null;
                    }

                    return Task.FromResult(true);
                },
                cancellationToken);
        }
        catch
        {
            await takeBack();
            throw;
        }

        await DeletePhotosAsync(removed, cancellationToken);
    }

    public async Task<IReadOnlyList<RecipeForReviewDto>> GetQueueAsync(CancellationToken cancellationToken)
    {
        var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
        return recipes.Values
            .Select(row => row.Value)
            .Where(recipe => recipe.Status == RecipeStatus.Pending
                || (recipe.Status == RecipeStatus.Live
                    && recipe.OwnerProfileId is not null
                    && recipe.UpdatedAt > recipe.CreatedAt
                    && !(recipe.ReviewedAt >= recipe.UpdatedAt)))
            .OrderBy(recipe => recipe.UpdatedAt)
            .Take(QueueLimit)
            .Select(recipe => ToReview(recipe, recipes))
            .ToList();
    }

    public async Task ReviewAsync(
        string subject,
        Guid id,
        ReviewRecipeCommand command,
        CancellationToken cancellationToken)
    {
        var reason = command.Reason?.Trim();
        if (!command.Approve && reason is not { Length: > 0 and <= ReasonMaxLength })
        {
            throw new RefusedException(RefusalReason.Invalid, "Give the author a short reason.");
        }

        var moderator = (await members.LoadAsync(subject, cancellationToken)).Profile;
        var now = UtcNow;
        Func<Task> takeBack = () => Task.CompletedTask;
        List<RecipeImage> removed = [];
        try
        {
            var isLogged = false;
            var reviewed = await catalogue.ChangeRecipeAsync(
                id,
                async recipe =>
                {
                    if (recipe.UpdatedAt != command.UpdatedAt || recipe.Status is not (RecipeStatus.Pending or RecipeStatus.Live))
                    {
                        throw new RefusedException(RefusalReason.Changed, "This recipe changed since you opened it. Look at it again.");
                    }

                    if (!isLogged)
                    {
                        takeBack = await LogAsync(
                            moderator,
                            command.Approve ? ApproveAction : RejectAction,
                            id,
                            command.Approve ? null : reason,
                            now,
                            cancellationToken);
                        isLogged = true;
                    }

                    recipe.Status = command.Approve ? RecipeStatus.Live : RecipeStatus.Rejected;
                    recipe.RejectionReason = command.Approve ? null : reason;
                    recipe.ReviewedAt = now;
                    var before = recipe.GetAllImages();
                    if (command.Approve)
                    {
                        recipe.ApproveImages();
                    }
                    else
                    {
                        recipe.EarlierImages = null;
                    }

                    removed = FindRemoved(before, recipe);
                    return true;
                },
                cancellationToken);
            if (reviewed is null)
            {
                throw new RefusedException(RefusalReason.NotFound, "This recipe was not found.");
            }
        }
        catch
        {
            await takeBack();
            throw;
        }

        await DeletePhotosAsync(removed, cancellationToken);
    }

    private static List<RecipeImage> FindRemoved(List<RecipeImage> before, Recipe recipe) =>
        before.ExceptBy(recipe.GetAllImages().Select(image => image.Id), image => image.Id).ToList();

    private static bool MayEdit(Profile editor, Recipe recipe) =>
        editor.Role >= ProfileRole.Moderator || recipe.OwnerProfileId == editor.Id;

    private static RecipeForReviewDto ToReview(Recipe recipe, IReadOnlyDictionary<Guid, Row<Recipe>> recipes) => new(
        RecipeViews.ToDetail(recipe, recipes, withNewPhotos: true),
        recipe.Status,
        recipe.RejectionReason,
        recipe.UpdatedAt);

    private Task<Func<Task>> LogAsync(
        Profile actor,
        string action,
        Guid recipeId,
        string? note,
        DateTime at,
        CancellationToken cancellationToken) =>
        moderationLog.AddAsync(
            new ModerationLogEntry
            {
                ActorId = actor.Id,
                Action = action,
                TargetType = LogTarget,
                TargetId = recipeId,
                Note = note,
                CreatedAt = at,
            },
            cancellationToken);

    private static void Apply(RecipeDraft draft, Recipe recipe, Profile editor)
    {
        recipe.Title = draft.Title!;
        recipe.Description = draft.Description!;
        recipe.Category = draft.Category;
        recipe.TastesLike = draft.TastesLike;
        recipe.Drinks = draft.Drinks?.ToList() ?? recipe.Drinks;
        recipe.BrewSpecs = new RecipeBrewSpecs(
            draft.CoffeeDoseInGrams,
            draft.CoffeeYieldInGrams,
            draft.MilkInMl,
            draft.CupSizeInMl,
            draft.Difficulty,
            draft.TimeInMinutes);
        recipe.Ingredients = draft.Ingredients!.Select(item => new RecipeIngredient(item.Name!, item.QuantityValue, item.Unit!)).ToList();
        recipe.Steps = draft.Steps!.Select(step => step!).ToList();
        if (draft.Photos is not null)
        {
            // A moderator has seen the photos in the form, so saving them approves them.
            var isModerator = editor.Role >= ProfileRole.Moderator;
            var known = recipe.GetAllImages();
            recipe.ReplaceImages(draft.Photos
                .Select(id => known.Find(image => image.Id == id) ?? new RecipeImage(id, $"/photos/{id}", null, false, editor.Id))
                .Select(image => image with { IsApproved = image.IsApproved || isModerator })
                .ToList());
        }
    }

    /// <summary>
    /// Checks the photos and marks the new ones as used, so that no upload is on two recipes.
    /// A new recipe also counts toward today's limit, which moderators do not have.
    /// </summary>
    /// <param name="current">Null when the recipe is new.</param>
    private Task<Profile> UsePhotosAsync(
        string subject,
        Guid recipeId,
        Recipe? current,
        IReadOnlyList<Guid>? photos,
        CancellationToken cancellationToken)
    {
        var isNew = current is null;

        // Older recipes may have more photos, and keep them.
        if (photos is not null && (photos.Count > Math.Max(MaxPhotos, current?.Images.Count ?? 0) || photos.Distinct().Count() != photos.Count))
        {
            throw new RefusedException(RefusalReason.Invalid, $"Add up to {MaxPhotos} photos.");
        }

        var added = (photos ?? []).Except(current?.GetAllImages().Select(image => image.Id) ?? []).ToList();
        return TableStorage.RetryAsync(
            async () =>
            {
                var member = await members.LoadAsync(subject, cancellationToken);
                var state = member.StateFor(UtcNow);
                if (isNew && state.RecipesAdded >= RecipesPerDay && member.Profile.Role < ProfileRole.Moderator)
                {
                    throw new RefusedException(
                        RefusalReason.DailyLimit,
                        $"You can share {RecipesPerDay} recipes a day. Come back tomorrow.");
                }

                var changes = added.ConvertAll(id =>
                    member.Photos.GetValueOrDefault(id) is { } photo && (photo.UsedBy is null || photo.UsedBy == recipeId)
                        ? Change.Put(Members.PhotoKey(id), photo with { UsedBy = recipeId })
                        : throw new RefusedException(RefusalReason.Invalid, "A photo is no longer available. Add it again."));
                if (isNew || changes.Count > 0)
                {
                    await members.SaveAsync(
                        member,
                        isNew ? state with { RecipesAdded = state.RecipesAdded + 1 } : state,
                        changes,
                        cupsChanged: false,
                        cancellationToken);
                }

                return member.Profile;
            },
            cancellationToken);
    }

    private async Task DeletePhotosAsync(List<RecipeImage> images, CancellationToken cancellationToken)
    {
        foreach (var uploads in images.Where(image => image.UploadedBy is not null).GroupBy(image => image.UploadedBy!.Value))
        {
            await ForgetPhotosAsync(uploads.Key, uploads.Select(image => image.Id).ToList(), cancellationToken);
        }

        await photoFiles.DeleteAsync(images.Select(image => image.Id), cancellationToken);
    }

    private Task ForgetPhotosAsync(Guid uploader, List<Guid> photos, CancellationToken cancellationToken) =>
        TableStorage.RetryAsync(
            async () =>
            {
                if (await members.LoadAsync(uploader, cancellationToken) is { } member)
                {
                    var changes = photos.Where(member.Photos.ContainsKey).Select(id => Change.Delete(Members.PhotoKey(id))).ToList();
                    await members.SaveAsync(member, member.State, changes, cupsChanged: false, cancellationToken);
                }

                return true;
            },
            cancellationToken);

    /// <summary>Returns the draft with outer spaces taken off, or refuses it.</summary>
    private static RecipeDraft Check(RecipeDraft draft)
    {
        var clean = draft with
        {
            Title = draft.Title?.Trim(),
            Description = draft.Description?.Trim(),
            TastesLike = draft.TastesLike?.Trim() is { Length: > 0 } tastesLike ? tastesLike : null,
            Ingredients = (draft.Ingredients ?? [])
                .Select(item => item with { Name = item.Name?.Trim(), Unit = item.Unit?.Trim() ?? string.Empty })
                .ToList(),
            Steps = (draft.Steps ?? []).Select(step => step?.Trim()).ToList(),
        };

        var isValid = IsText(clean.Title, 100)
            && IsText(clean.Description, 2000)
            && (clean.TastesLike is null || IsText(clean.TastesLike, Recipe.TastesLikeMaxLength))
            && (clean.Drinks is null
                || (clean.Drinks.Count <= Recipe.MaxDrinks
                    && clean.Drinks.Distinct().Count() == clean.Drinks.Count
                    && clean.Drinks.All(id => StartingLists.AllDrinks.Any(drink => drink.Id == id))))
            && Enum.IsDefined(clean.Category)
            && Enum.IsDefined(clean.Difficulty)
            && clean.TimeInMinutes is > 0 and <= 2880
            && IsAmount(clean.CoffeeDoseInGrams, 1000)
            && IsAmount(clean.CoffeeYieldInGrams, 5000)
            && IsAmount(clean.MilkInMl, 5000)
            && IsAmount(clean.CupSizeInMl, 5000)
            && clean.Ingredients!.Count is > 0 and <= MaxLines
            && clean.Ingredients.All(item =>
                IsText(item.Name, 100) && item.Unit!.Length <= 20 && item.QuantityValue > 0 && IsAmount(item.QuantityValue, 10000))
            && clean.Steps!.Count is > 0 and <= MaxLines
            && clean.Steps.All(step => IsText(step, 1000));

        return isValid
            ? clean
            : throw new RefusedException(
                RefusalReason.Invalid,
                "Give the recipe a title, a description, a time, and at least one ingredient and step.");

        static bool IsText(string? text, int maxLength) => text is { Length: > 0 } && text.Length <= maxLength;
        static bool IsAmount(decimal? amount, int max) =>
            amount is null || (amount >= 0 && amount <= max && decimal.Round(amount.Value, 2) == amount);
    }
}
