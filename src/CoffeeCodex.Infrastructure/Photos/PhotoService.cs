using CoffeeCodex.Application;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Photos;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Photos;

internal sealed class PhotoService(
    TableStorage storage,
    Members members,
    Catalogue catalogue,
    PhotoFiles files,
    TimeProvider timeProvider) : IPhotoService
{
    private const int PhotosPerDay = 40;

    public Task<Guid> AddAsync(string subject, byte[] content, CancellationToken cancellationToken) =>
        StoreAsync(subject, content, null, cancellationToken);

    public Task<Guid> SetCupPhotoAsync(string subject, Guid cupId, byte[] content, CancellationToken cancellationToken) =>
        StoreAsync(subject, content, cupId, cancellationToken);

    public async Task<bool> RemoveCupPhotoAsync(string subject, Guid cupId, CancellationToken cancellationToken)
    {
        var (isFound, photoId) = await TableStorage.RetryAsync(
            async () =>
            {
                var member = await members.LoadAsync(subject, cancellationToken);
                if (member.Cups.GetValueOrDefault(cupId) is not { } cup)
                {
                    return (false, (Guid?)null);
                }

                var earlier = cup.PhotoId;
                if (earlier is not null)
                {
                    cup.PhotoId = null;
                    await members.SaveAsync(
                        member,
                        member.State,
                        [Change.Put(Members.CupKey(cupId), cup), Change.Delete(Members.PhotoKey(earlier.Value))],
                        cupsChanged: false,
                        cancellationToken);
                }

                return (true, earlier);
            },
            cancellationToken);
        await files.DeleteAsync(photoId is null ? [] : [photoId.Value], cancellationToken);
        return isFound;
    }

    public async Task<PhotoContent?> GetPublicAsync(Guid id, CancellationToken cancellationToken)
    {
        var recipes = await catalogue.Recipes.GetAsync(cancellationToken);
        return recipes.Values.Any(row => row.Value.Status == RecipeStatus.Live
                && row.Value.Images.Exists(image => image.Id == id && image.IsApproved))
            ? await files.FindAsync(id, cancellationToken)
            : null;
    }

    public async Task<PhotoContent?> GetForMemberAsync(string subject, Guid id, CancellationToken cancellationToken)
    {
        if (await members.FindIdAsync(subject, cancellationToken) is not { } viewer)
        {
            return null;
        }

        var partition = Catalogue.Key(viewer);
        if (await storage.FindAsync<Photo>(Tables.Members, partition, Members.PhotoKey(id), cancellationToken) is null)
        {
            // Someone else's photo shows only on a recipe, to its author and to moderators.
            var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
            var recipe = recipes.Values.FirstOrDefault(row => row.Value.Images.Exists(image => image.Id == id))?.Value;
            var profile = await storage.FindAsync<Profile>(Tables.Members, partition, Members.ProfileKey, cancellationToken);
            if (recipe is null || (recipe.OwnerProfileId != viewer && !(profile?.Value.Role >= ProfileRole.Moderator)))
            {
                return null;
            }
        }

        return await files.FindAsync(id, cancellationToken);
    }

    /// <param name="cupId">The cup whose photo it replaces, or null to keep it for a recipe.</param>
    private async Task<Guid> StoreAsync(string subject, byte[] content, Guid? cupId, CancellationToken cancellationToken)
    {
        if (content.Length > Photo.MaxBytes || FindType(content) is not { } contentType)
        {
            throw new RefusedException(RefusalReason.Invalid, "Send a JPEG or WebP photo of up to 1 MB.");
        }

        // Checked before the upload too, so that refused photos are never stored.
        Check(await members.LoadAsync(subject, cancellationToken), cupId);
        var id = Guid.CreateVersion7();
        await files.SaveAsync(id, content, contentType, cancellationToken);
        Guid? earlier;
        try
        {
            earlier = await TableStorage.RetryAsync(
                async () =>
                {
                    var member = await members.LoadAsync(subject, cancellationToken);
                    var cup = Check(member, cupId);
                    var replaced = cup?.PhotoId;
                    List<Change> changes = [Change.Add(Members.PhotoKey(id), new Photo(id, content.Length, UtcNow, cupId))];
                    if (cup is not null)
                    {
                        cup.PhotoId = id;
                        changes.Add(Change.Put(Members.CupKey(cup.Id), cup));
                    }

                    if (replaced is not null)
                    {
                        changes.Add(Change.Delete(Members.PhotoKey(replaced.Value)));
                    }

                    await members.SaveAsync(member, member.State, changes, cupsChanged: false, cancellationToken);
                    return replaced;
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is RefusedException or ConflictException)
        {
            await files.DeleteAsync([id], CancellationToken.None);
            throw;
        }

        await files.DeleteAsync(earlier is null ? [] : [earlier.Value], cancellationToken);
        return id;
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    private CheckIn? Check(Member member, Guid? cupId)
    {
        var cup = cupId is null
            ? null
            : member.Cups.GetValueOrDefault(cupId.Value)
                ?? throw new RefusedException(RefusalReason.NotFound, "This cup was not found.");
        var startOfToday = Member.StartOfDay(UtcNow);
        return member.Photos.Values.Count(photo => photo.CreatedAt >= startOfToday) < PhotosPerDay
            ? cup
            : throw new RefusedException(
                RefusalReason.DailyLimit,
                $"You can add {PhotosPerDay} photos a day. Come back tomorrow.");
    }

    /// <summary>Goes by the first bytes, not by what the sender says it is.</summary>
    private static string? FindType(ReadOnlySpan<byte> content) =>
        content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : content.Length > 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8) ? "image/webp"
        : null;
}
