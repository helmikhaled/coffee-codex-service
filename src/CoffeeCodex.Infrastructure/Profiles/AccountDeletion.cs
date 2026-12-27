using Azure.Data.Tables;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Photos;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Moderation;
using CoffeeCodex.Infrastructure.Photos;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Profiles;

/// <summary>Works from the outside in. The sign-in goes last, so that a repeated request still finds what is left.</summary>
internal sealed class AccountDeletion(
    TableStorage storage,
    Members members,
    Catalogue catalogue,
    PhotoFiles photoFiles,
    Reports reports,
    DeletedAccounts deletedAccounts,
    MemberChanges memberChanges) : IAccountDeletion
{
    private const string FormerMember = "Former member";

    public async Task DeleteAsync(string subject, bool keepRecipes, CancellationToken cancellationToken)
    {
        if (await members.FindIdAsync(subject, cancellationToken) is not { } id)
        {
            return;
        }

        await deletedAccounts.AddAsync(id, cancellationToken);
        await DeleteRecipesAsync(id, keepRecipes, cancellationToken);
        await ForgetPlacesAsync(id, cancellationToken);
        var sent = (await reports.GetOpenAsync(cancellationToken)).Where(report => report.ReporterId == id);
        await reports.CloseAsync(sent, cancellationToken);
        await DeleteLinksAsync(ProfileRepository.HandlePartition, id, cancellationToken);
        await DeleteLinksAsync(Members.EmailPartition, id, cancellationToken);
        await DeleteRowsAsync(id, cancellationToken);
        await DeleteLinksAsync(Members.SignInPartition, id, cancellationToken, last: Members.SignInKey(subject));
    }

    private async Task DeleteRecipesAsync(Guid id, bool keepLive, CancellationToken cancellationToken)
    {
        var own = (await catalogue.Recipes.RefreshAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(recipe => recipe.OwnerProfileId == id || recipe.GetAllImages().Exists(image => image.UploadedBy == id))
            .Select(recipe => recipe.Id)
            .ToList();
        foreach (var recipeId in own)
        {
            List<RecipeImage> removed = [];
            await catalogue.ChangeRecipeAsync(
                recipeId,
                recipe =>
                {
                    var before = recipe.GetAllImages();
                    if (recipe.OwnerProfileId != id)
                    {
                        // A moderator's photo on someone else's recipe belongs to the recipe.
                        recipe.Images = recipe.Images.ConvertAll(WithoutUploader);
                        recipe.EarlierImages = recipe.EarlierImages?.ConvertAll(WithoutUploader);
                    }
                    else if (keepLive && recipe.Status == RecipeStatus.Live)
                    {
                        recipe.OwnerProfileId = Guid.Empty;
                        recipe.Author = new Author(Guid.Empty, FormerMember, null);
                        recipe.Images = recipe.GetShownImages().ConvertAll(image => image with { UploadedBy = null });
                        recipe.EarlierImages = null;
                    }
                    else
                    {
                        Empty(recipe);
                    }

                    removed = before.ExceptBy(recipe.GetAllImages().Select(image => image.Id), image => image.Id).ToList();
                    return Task.FromResult(true);
                },
                cancellationToken);
            await photoFiles.DeleteAsync(removed.Select(image => image.Id), cancellationToken);
        }

        RecipeImage WithoutUploader(RecipeImage image) => image.UploadedBy == id ? image with { UploadedBy = null } : image;
    }

    /// <summary>The empty row stays, as remixes and other people's cups point to it.</summary>
    private static void Empty(Recipe recipe)
    {
        recipe.Status = RecipeStatus.Removed;
        recipe.OwnerProfileId = null;
        recipe.Author = new Author(Guid.Empty, string.Empty, null);
        recipe.Slug = Catalogue.Key(recipe.Id);
        recipe.Title = recipe.Description = string.Empty;
        recipe.TastesLike = recipe.RejectionReason = null;
        recipe.BrewSpecs = null;
        recipe.Drinks = [];
        recipe.Ingredients = [];
        recipe.Steps = [];
        recipe.Images = [];
        recipe.EarlierImages = null;
        recipe.Tags = [];
    }

    /// <summary>Cafes that they added stay for everyone, without saying who added them.</summary>
    private async Task ForgetPlacesAsync(Guid id, CancellationToken cancellationToken)
    {
        var places = (await catalogue.Places.RefreshAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(place => place.CreatedByProfileId == id || place.ClaimedByProfileId == id)
            .Select(place => place.Id)
            .ToList();
        foreach (var placeId in places)
        {
            await catalogue.ChangePlaceAsync(
                placeId,
                place =>
                {
                    place.CreatedByProfileId = place.CreatedByProfileId == id ? null : place.CreatedByProfileId;
                    place.ClaimedByProfileId = place.ClaimedByProfileId == id ? null : place.ClaimedByProfileId;
                    return Task.FromResult(true);
                },
                cancellationToken);
        }
    }

    private async Task DeleteLinksAsync(string partition, Guid id, CancellationToken cancellationToken, string? last = null)
    {
        var links = (await storage.ListAsync(Tables.Lookups, partition, cancellationToken))
            .Where(row => TableStorage.ToRow<Members.ProfileLink>(row).Value.ProfileId == id)
            .Select(row => row.RowKey);
        foreach (var key in links.OrderBy(key => key == last))
        {
            await storage.DeleteAsync(Tables.Lookups, partition, key, cancellationToken);
        }
    }

    /// <summary>The profile and state go first, and only as they were read, so that nothing can be saved in between.</summary>
    private Task DeleteRowsAsync(Guid id, CancellationToken cancellationToken) => TableStorage.RetryAsync(
        async () =>
        {
            var partition = Catalogue.Key(id);
            var rows = await storage.ListAsync(Tables.Members, partition, cancellationToken);
            var onRecipes = (await catalogue.Recipes.RefreshAsync(cancellationToken)).Values
                .SelectMany(row => row.Value.GetAllImages())
                .Select(image => image.Id)
                .ToHashSet();
            var photos = rows.Where(row => row.RowKey.StartsWith(Members.PhotoPrefix, StringComparison.Ordinal))
                .Select(row => TableStorage.ToRow<Photo>(row).Value.Id)
                .Where(photo => !onRecipes.Contains(photo));
            await photoFiles.DeleteAsync(photos, cancellationToken);

            await memberChanges.SendAsync(id, cancellationToken);
            foreach (var batch in rows
                .OrderByDescending(row => row.RowKey is Members.ProfileKey or Members.StateKey)
                .Select(row => new Change(TableTransactionActionType.Delete, row.RowKey, null, row.ETag))
                .Chunk(TableStorage.MaxChanges))
            {
                await storage.SaveAsync(Tables.Members, partition, batch, cancellationToken);
            }

            return true;
        },
        cancellationToken);
}

/// <summary>Remembers which accounts were deleted, by their random id, so that restoring a backup never brings them back.</summary>
internal sealed class DeletedAccounts(TableStorage storage, TimeProvider timeProvider)
{
    public const string Partition = "deleted";

    public Task AddAsync(Guid id, CancellationToken cancellationToken) => storage.SaveAsync(
        Tables.Moderation,
        Partition,
        [Change.Put(Catalogue.Key(id), new DeletedAccount(timeProvider.GetUtcNow().UtcDateTime))],
        cancellationToken);

    public async Task<HashSet<string>> GetIdsAsync(CancellationToken cancellationToken) =>
        (await storage.ListAsync(Tables.Moderation, Partition, cancellationToken)).Select(row => row.RowKey).ToHashSet();

    private sealed record DeletedAccount(DateTime DeletedAt);
}
