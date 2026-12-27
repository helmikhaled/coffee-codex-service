using System.Text.Json;
using CoffeeCodex.Application;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Moderation;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Places;

internal sealed class MenuService(
    Catalogue catalogue,
    Members members,
    ModerationLog log,
    TimeProvider timeProvider) : IMenuService
{
    private const int AnswersPerDay = 50;
    private const int MaxSourceLength = 500;

    private static readonly JsonSerializerOptions FileFormat = new(JsonSerializerDefaults.Web);

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public static Guid ChainId(string slug) => StartingLists.IdFor("chain", slug);

    public async Task<IReadOnlyList<MenuDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        var menus = await catalogue.Menus.RefreshAsync(cancellationToken);
        var places = await catalogue.Places.GetAsync(cancellationToken);
        var outlets = places.Values.Where(row => row.Value.Status == PlaceStatus.Active).ToLookup(row => row.Value.ChainSlug);
        var chains = StartingLists.Chains
            .Select(chain => ToDto(ChainId(chain.Slug), chain.Name, true, outlets[chain.Slug].Count()))
            .OrderByDescending(menu => menu.Outlets)
            .ThenBy(menu => menu.Name, StringComparer.OrdinalIgnoreCase);
        var own = menus.Keys
            .Where(places.ContainsKey)
            .Select(id => (Id: id, Place: places[id].Value))
            .Select(found => ToDto(found.Id, $"{found.Place.Name}, {StartingLists.AreaName(found.Place.AreaSlug)}", false, 1))
            .OrderBy(menu => menu.Name, StringComparer.OrdinalIgnoreCase);
        return [.. chains, .. own];

        MenuDto ToDto(Guid id, string name, bool isChain, int count)
        {
            var menu = menus.GetValueOrDefault(id)?.Value;
            return new MenuDto(id, name, isChain, count, menu?.Drinks ?? [], menu?.Source, menu?.Drinks.Count > 0 ? menu.CheckedAt : null);
        }
    }

    public async Task SaveAsync(string subject, Guid id, SaveMenuCommand command, CancellationToken cancellationToken)
    {
        var drinks = (command.Drinks ?? []).Distinct().ToList();
        var source = string.IsNullOrWhiteSpace(command.Source) ? null : command.Source.Trim();
        if (!drinks.TrueForAll(IsDrink) || !IsValidSource(source))
        {
            throw new RefusedException(RefusalReason.Invalid, "Choose drinks from the list, and use a full https link.");
        }

        if (!StartingLists.Chains.Any(chain => ChainId(chain.Slug) == id)
            && !(await catalogue.Places.RefreshAsync(cancellationToken)).ContainsKey(id))
        {
            throw new RefusedException(RefusalReason.NotFound, "This cafe is not available.");
        }

        var moderator = await members.LoadAsync(subject, cancellationToken);
        var takeBack = await log.AddAsync(
            new ModerationLogEntry
            {
                ActorId = moderator.Profile.Id,
                Action = "menu.save",
                TargetType = "menu",
                TargetId = id,
                Note = $"{drinks.Count} drinks",
                CreatedAt = UtcNow,
            },
            cancellationToken);
        try
        {
            await PutAsync(id, new Menu(drinks, source, UtcNow), cancellationToken);
        }
        catch
        {
            await takeBack();
            throw;
        }
    }

    public Task AnswerAsync(string subject, AnswerDrinkCommand command, CancellationToken cancellationToken) =>
        TableStorage.RetryAsync(
            async () =>
            {
                var place = (await catalogue.Places.GetAsync(cancellationToken)).GetValueOrDefault(command.PlaceId)?.Value;
                if (place?.Status != PlaceStatus.Active || !IsDrink(command.DrinkId))
                {
                    throw new RefusedException(RefusalReason.NotFound, "This cafe or drink is not available.");
                }

                var member = await members.LoadAsync(subject, cancellationToken);
                var known = member.Answers.FirstOrDefault(answer => answer.PlaceId == place.Id && answer.DrinkId == command.DrinkId);
                var today = Member.StartOfDay(UtcNow);
                if (known is null && member.Answers.Count(answer => answer.AnsweredAt >= today) >= AnswersPerDay)
                {
                    throw new RefusedException(RefusalReason.DailyLimit, $"You can answer {AnswersPerDay} times a day. Come back tomorrow.");
                }

                var answer = new DrinkAnswer(place.Id, command.DrinkId, command.Serves, UtcNow);
                await members.SaveAsync(
                    member,
                    member.State,
                    [Change.Put(Members.AnswerKey(place.Id, command.DrinkId), answer)],
                    cupsChanged: true,
                    cancellationToken);
                return true;
            },
            cancellationToken);

    /// <summary>Loads chain menus that were checked by hand. Nothing is saved when any of them has a mistake.</summary>
    public async Task<int> ImportAsync(Stream json, CancellationToken cancellationToken)
    {
        var file = await JsonSerializer.DeserializeAsync<List<ChainMenu>>(json, FileFormat, cancellationToken) ?? [];
        var menus = file.ConvertAll(item => (
            Id: ChainId((StartingLists.Chains.FirstOrDefault(chain => chain.Slug == item.Chain)
                ?? throw new InvalidDataException($"There is no chain '{item.Chain}'.")).Slug),
            Menu: new Menu(
                item.Drinks.ConvertAll(slug => (StartingLists.AllDrinks.FirstOrDefault(drink => drink.Slug == slug)
                    ?? throw new InvalidDataException($"There is no drink '{slug}' ({item.Chain}).")).Id),
                IsValidSource(item.Source) ? item.Source : throw new InvalidDataException($"The link of '{item.Chain}' is not valid."),
                item.CheckedOn.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))));
        foreach (var (id, menu) in menus)
        {
            await PutAsync(id, menu, cancellationToken);
        }

        return menus.Count;
    }

    private async Task PutAsync(Guid id, Menu menu, CancellationToken cancellationToken)
    {
        await catalogue.SaveAsync(Catalogue.MenuPartition, [Change.Put(Catalogue.Key(id), menu)], cancellationToken);
        await catalogue.Menus.RefreshAsync(cancellationToken);
    }

    private static bool IsDrink(Guid id) => StartingLists.AllDrinks.Any(drink => drink.Id == id);

    private static bool IsValidSource(string? source) => source is null
        || (source.Length <= MaxSourceLength && Uri.TryCreate(source, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps);

    private sealed record ChainMenu(string Chain, string? Source, DateOnly CheckedOn, List<string> Drinks);
}
