using System.Text.Json.Nodes;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Moderation;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Storage;
using CoffeeCodex.Shared.Pagination;

namespace CoffeeCodex.Infrastructure.Profiles;

/// <summary>Remembers the profiles it gave out in one request, and saves what changed on them.</summary>
internal sealed class ProfileRepository(
    TableStorage storage,
    Members members,
    Catalogue catalogue,
    ModerationLog moderationLog,
    MemberChanges memberChanges) : IProfileRepository
{
    public const string HandlePartition = "handle";

    private readonly Dictionary<Guid, (Profile Profile, JsonObject Saved)> _given = [];
    private readonly List<ModerationLogEntry> _logEntries = [];

    public async Task<Profile?> FindBySubjectAsync(string subject, CancellationToken cancellationToken) =>
        await members.FindIdAsync(subject, cancellationToken) is { } id ? await FindByIdAsync(id, cancellationToken) : null;

    public async Task<Profile?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        if (_given.TryGetValue(id, out var given))
        {
            return given.Profile;
        }

        var row = await FindRowAsync(id, cancellationToken);
        return row is null ? null : Give(row.Value);
    }

    public async Task<Profile?> FindByEmailAsync(string emailKey, CancellationToken cancellationToken) =>
        await members.FindIdByEmailAsync(emailKey, cancellationToken) is { } id ? await FindByIdAsync(id, cancellationToken) : null;

    public async Task LinkSignInAsync(string subject, Guid profileId, CancellationToken cancellationToken)
    {
        try
        {
            await members.LinkSignInAsync(subject, profileId, cancellationToken);
        }
        catch (ConflictException)
        {
            // Another request of the same person was first.
        }
    }

    public async Task<bool> TryTakeEmailAsync(string emailKey, Guid profileId, CancellationToken cancellationToken)
    {
        try
        {
            await members.LinkEmailAsync(emailKey, profileId, cancellationToken);
            return true;
        }
        catch (ConflictException)
        {
            return await members.FindIdByEmailAsync(emailKey, cancellationToken) == profileId;
        }
    }

    public async Task<bool> IsHandleTakenAsync(string handle, CancellationToken cancellationToken) =>
        await storage.FindAsync<HandleLink>(Tables.Lookups, HandlePartition, handle, cancellationToken) is not null;

    public async Task<PagedResponse<ProfileDto>> SearchAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var found = (await storage.ListAsync(Tables.Lookups, HandlePartition, cancellationToken))
            .Select(TableStorage.ToRow<HandleLink>)
            .Where(link => string.IsNullOrEmpty(search)
                || link.Key.Contains(search, StringComparison.OrdinalIgnoreCase)
                || link.Value.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(link => link.Value.CreatedAt)
            .ThenBy(link => link.Value.ProfileId)
            .ToList();
        page = Math.Min(page, Math.Max(1, (found.Count + pageSize - 1) / pageSize));
        var links = found.Skip((page - 1) * pageSize).Take(pageSize);
        var profiles = await Task.WhenAll(links.Select(link => FindRowAsync(link.Value.ProfileId, cancellationToken)));
        return new PagedResponse<ProfileDto>(
            profiles.OfType<Row<Profile>>().Select(row => ProfileDto.From(row.Value)).ToList(),
            page,
            pageSize,
            found.Count);
    }

    public async Task<bool> TryAddAsync(Profile profile, CancellationToken cancellationToken)
    {
        if (!await TryTakeHandleAsync(profile, cancellationToken))
        {
            return false;
        }

        // Finish it even when the visitor leaves now: an address without a profile could never sign in again.
        cancellationToken = CancellationToken.None;
        if (profile.EmailKey is not null && !await TryTakeEmailAsync(profile.EmailKey, profile.Id, cancellationToken))
        {
            await FreeHandleAsync(profile.Handle);
            return false;
        }

        await storage.SaveAsync(
            Tables.Members,
            Catalogue.Key(profile.Id),
            [Change.Add(Members.ProfileKey, profile), Change.Add(Members.StateKey, new MemberState())],
            cancellationToken);
        try
        {
            // Last, so that a sign-in always leads to a complete profile.
            await members.LinkSignInAsync(profile.Auth0Subject, profile.Id, cancellationToken);
        }
        catch (ConflictException)
        {
            await storage.SaveAsync(
                Tables.Members,
                Catalogue.Key(profile.Id),
                [Change.Delete(Members.ProfileKey), Change.Delete(Members.StateKey)],
                CancellationToken.None);
            await FreeHandleAsync(profile.Handle);
            if (profile.EmailKey is not null)
            {
                await members.UnlinkEmailAsync(profile.EmailKey, CancellationToken.None);
            }

            return false;
        }

        Give(profile);
        return true;
    }

    public void AddLogEntry(ModerationLogEntry entry) => _logEntries.Add(entry);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        foreach (var entry in _logEntries)
        {
            await moderationLog.AddAsync(entry, cancellationToken);
        }

        _logEntries.Clear();
        foreach (var (profile, saved) in _given.Values.ToList())
        {
            var changed = ToJson(profile);
            var changes = changed.Where(item => !JsonNode.DeepEquals(item.Value, saved[item.Key]))
                .Select(item => item.Key)
                .Concat(saved.Select(item => item.Key).Where(key => !changed.ContainsKey(key)))
                .ToHashSet();
            if (changes.Count == 0)
            {
                continue;
            }

            var earlierHandle = (string)saved[nameof(Profile.Handle)]!;
            if (profile.Handle != earlierHandle && !await TryTakeHandleAsync(profile, cancellationToken))
            {
                return false;
            }

            if (changes.Overlaps([nameof(Profile.IsPrivate), nameof(Profile.EmailKey), nameof(Profile.IsLeftOut)]))
            {
                // Their latest cups or their scores go or come back.
                await memberChanges.SendAsync(profile.Id, cancellationToken);
            }

            await SaveChangesAsync(profile.Id, changed, changes, cancellationToken);
            if (profile.Handle != earlierHandle)
            {
                await FreeHandleAsync(earlierHandle);
            }
            else if (changes.Contains(nameof(Profile.DisplayName)))
            {
                await storage.SaveAsync(
                    Tables.Lookups,
                    HandlePartition,
                    [Change.Put(profile.Handle, HandleLink.To(profile))],
                    cancellationToken);
            }

            if (changes.Contains(nameof(Profile.DisplayName)) || changes.Contains(nameof(Profile.AvatarUrl)))
            {
                await RenameAuthorAsync(profile, cancellationToken);
            }

            Give(profile);
        }

        return true;
    }

    /// <summary>Changes only these columns, so that a role change and a new name at the same moment both stay.</summary>
    private Task SaveChangesAsync(Guid id, JsonObject changed, HashSet<string> columns, CancellationToken cancellationToken) =>
        TableStorage.RetryAsync(
            async () =>
            {
                var row = await FindRowAsync(id, cancellationToken)
                    ?? throw new InvalidOperationException("The profile is gone.");
                var current = ToJson(row.Value);
                foreach (var column in columns)
                {
                    current[column] = changed[column]?.DeepClone();
                }

                await storage.SaveAsync(
                    Tables.Members,
                    Catalogue.Key(id),
                    [Change.Update(row.Key, current, row.ETag)],
                    cancellationToken);
                return true;
            },
            cancellationToken);

    private async Task RenameAuthorAsync(Profile profile, CancellationToken cancellationToken)
    {
        var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
        foreach (var recipe in recipes.Values.Where(row => row.Value.OwnerProfileId == profile.Id))
        {
            await catalogue.ChangeRecipeAsync(
                recipe.Value.Id,
                current =>
                {
                    current.Author = new Author(profile.Id, profile.DisplayName, profile.AvatarUrl);
                    return Task.FromResult(true);
                },
                cancellationToken);
        }
    }

    private async Task<bool> TryTakeHandleAsync(Profile profile, CancellationToken cancellationToken)
    {
        try
        {
            await storage.SaveAsync(
                Tables.Lookups,
                HandlePartition,
                [Change.Add(profile.Handle, HandleLink.To(profile))],
                cancellationToken);
            return true;
        }
        catch (ConflictException)
        {
            return false;
        }
    }

    private Task FreeHandleAsync(string handle) =>
        storage.SaveAsync(Tables.Lookups, HandlePartition, [Change.Delete(handle)], CancellationToken.None);

    private Task<Row<Profile>?> FindRowAsync(Guid id, CancellationToken cancellationToken) =>
        storage.FindAsync<Profile>(Tables.Members, Catalogue.Key(id), Members.ProfileKey, cancellationToken);

    private Profile Give(Profile profile)
    {
        _given[profile.Id] = (profile, ToJson(profile));
        return profile;
    }

    private static JsonObject ToJson(Profile profile) => JsonNode.Parse(TableStorage.ToJson(profile))!.AsObject();
}

/// <summary>Has what the admin's search needs.</summary>
internal sealed record HandleLink(Guid ProfileId, string DisplayName, DateTime CreatedAt)
{
    public static HandleLink To(Profile profile) => new(profile.Id, profile.DisplayName, profile.CreatedAt);
}
