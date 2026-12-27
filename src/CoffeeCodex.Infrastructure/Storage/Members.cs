using System.Security.Cryptography;
using System.Text;
using Azure;
using CoffeeCodex.Application;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Photos;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Infrastructure.ReadModels;

namespace CoffeeCodex.Infrastructure.Storage;

/// <summary>Changes with every save of a member's data, so two saves at once never both succeed.</summary>
internal sealed record MemberState
{
    /// <summary>The cups on the person's list, best first.</summary>
    public IReadOnlyList<Guid> Ranked { get; init; } = [];

    /// <summary>The Malaysian day that the counts are for.</summary>
    public DateTime Day { get; init; }

    public int PlacesAdded { get; init; }

    public int RecipesAdded { get; init; }

    public int ReportsSent { get; init; }
}

/// <summary>Everything of one person, as it was when it was read.</summary>
internal sealed class Member
{
    /// <summary>Malaysia has one time zone and no daylight saving.</summary>
    private static readonly TimeSpan MalaysiaOffset = TimeSpan.FromHours(8);

    public required Profile Profile { get; init; }

    public required MemberState State { get; init; }

    public required ETag StateETag { get; init; }

    public required IReadOnlyDictionary<Guid, CheckIn> Cups { get; init; }

    public required IReadOnlyDictionary<Guid, Photo> Photos { get; init; }

    public required IReadOnlyList<DrinkAnswer> Answers { get; init; }

    /// <summary>Daily limits start again at midnight in Malaysia.</summary>
    public static DateTime StartOfDay(DateTime utcNow) => (utcNow + MalaysiaOffset).Date - MalaysiaOffset;

    /// <summary>The cups on the list with their scores and ranks, best first.</summary>
    public List<CheckIn> GetRanked()
    {
        var ranked = State.Ranked.Select(id => Cups[id]).ToList();
        RankingRules.ScoreAll(ranked);
        return ranked;
    }

    /// <summary>Today's counts, which are zero again on a new day.</summary>
    public MemberState StateFor(DateTime utcNow) =>
        State.Day == StartOfDay(utcNow) ? State : new MemberState { Ranked = State.Ranked, Day = StartOfDay(utcNow) };
}

internal sealed class Members(TableStorage storage, MemberChanges changed)
{
    public const string ProfileKey = "profile";
    public const string StateKey = "state";
    public const string CupPrefix = "cup_";
    public const string PhotoPrefix = "photo_";
    public const string AnswerPrefix = "serves_";

    public const string SignInPartition = "sub";
    public const string EmailPartition = "email";

    /// <summary>A sign-in id may hold characters that a key cannot.</summary>
    public static string SignInKey(string subject) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(subject)));

    public static string CupKey(Guid id) => $"{CupPrefix}{id:D}";

    public static string PhotoKey(Guid id) => $"{PhotoPrefix}{id:D}";

    public static string AnswerKey(Guid placeId, Guid drinkId) => $"{AnswerPrefix}{placeId:D}_{drinkId:D}";

    public async Task<Guid?> FindIdAsync(string subject, CancellationToken cancellationToken) =>
        (await storage.FindAsync<ProfileLink>(Tables.Lookups, SignInPartition, SignInKey(subject), cancellationToken))?.Value.ProfileId;

    public async Task<Guid?> FindIdByEmailAsync(string emailKey, CancellationToken cancellationToken) =>
        (await storage.FindAsync<ProfileLink>(Tables.Lookups, EmailPartition, emailKey, cancellationToken))?.Value.ProfileId;

    /// <exception cref="ConflictException">The address already belongs to a profile.</exception>
    public Task LinkEmailAsync(string emailKey, Guid profileId, CancellationToken cancellationToken) =>
        storage.SaveAsync(Tables.Lookups, EmailPartition, [Change.Add(emailKey, new ProfileLink(profileId))], cancellationToken);

    public Task UnlinkEmailAsync(string emailKey, CancellationToken cancellationToken) =>
        storage.DeleteAsync(Tables.Lookups, EmailPartition, emailKey, cancellationToken);

    /// <exception cref="ConflictException">Someone else already signed in with it.</exception>
    public Task LinkSignInAsync(string subject, Guid profileId, CancellationToken cancellationToken) =>
        storage.SaveAsync(
            Tables.Lookups,
            SignInPartition,
            [Change.Add(SignInKey(subject), new ProfileLink(profileId))],
            cancellationToken);

    /// <exception cref="RefusedException">The person has no profile yet.</exception>
    public async Task<Member> LoadAsync(string subject, CancellationToken cancellationToken) =>
        (await FindIdAsync(subject, cancellationToken) is { } id ? await LoadAsync(id, cancellationToken) : null)
        ?? throw new RefusedException(RefusalReason.NotFound, "Your profile was not found. Sign in again.");

    public async Task<Member?> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = await storage.ListAsync(Tables.Members, Catalogue.Key(id), cancellationToken);
        if (rows.Find(row => row.RowKey == ProfileKey) is not { } profile
            || rows.Find(row => row.RowKey == StateKey) is not { } state)
        {
            return null;
        }

        return new Member
        {
            Profile = TableStorage.ToRow<Profile>(profile).Value,
            State = TableStorage.ToRow<MemberState>(state).Value,
            StateETag = state.ETag,
            Cups = rows.Where(row => row.RowKey.StartsWith(CupPrefix, StringComparison.Ordinal))
                .Select(row => TableStorage.ToRow<CheckIn>(row).Value)
                .ToDictionary(cup => cup.Id),
            Photos = rows.Where(row => row.RowKey.StartsWith(PhotoPrefix, StringComparison.Ordinal))
                .Select(row => TableStorage.ToRow<Photo>(row).Value)
                .ToDictionary(photo => photo.Id),
            Answers = rows.Where(row => row.RowKey.StartsWith(AnswerPrefix, StringComparison.Ordinal))
                .Select(row => TableStorage.ToRow<DrinkAnswer>(row).Value)
                .ToList(),
        };
    }

    /// <summary>Saves only when nothing of this person changed since it was read.</summary>
    /// <param name="cupsChanged">Whether ratings, prices and counts have to be worked out again.</param>
    public async Task SaveAsync(
        Member member,
        MemberState state,
        IReadOnlyCollection<Change> changes,
        bool cupsChanged,
        CancellationToken cancellationToken)
    {
        if (cupsChanged)
        {
            // Before saving, so that it is never forgotten. It is handled a little later, or finds nothing to do.
            await changed.SendAsync(member.Profile.Id, cancellationToken);
        }

        var partition = Catalogue.Key(member.Profile.Id);
        var first = changes.Take(TableStorage.MaxChanges - 1);
        await storage.SaveAsync(
            Tables.Members,
            partition,
            [Change.Update(StateKey, state, member.StateETag), .. first],
            cancellationToken);

        // Only taking off a drink that someone logged about a hundred times gets here. Its cups are off the list already.
        foreach (var rest in changes.Skip(TableStorage.MaxChanges - 1).Chunk(TableStorage.MaxChanges))
        {
            await storage.SaveAsync(Tables.Members, partition, rest, cancellationToken);
        }
    }

    internal sealed record ProfileLink(Guid ProfileId);
}
