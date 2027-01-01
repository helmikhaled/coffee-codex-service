using CoffeeCodex.Application;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Photos;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Cups;

internal sealed class CupService(
    Members members,
    Catalogue catalogue,
    PhotoFiles photoFiles,
    StreetFinder streets,
    TimeProvider timeProvider) : ICupService
{
    private const int CupsPerDay = 30;
    private const int PlacesPerDay = 10;
    private const int CupsPerImport = 100;

    /// <summary>About 50 metres.</summary>
    private const double NearbyDegrees = 0.00045;
    private const double SimilarName = 0.45;

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public Task<IReadOnlyList<DrinkDto>> GetDrinksAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DrinkDto>>(StartingLists.AllDrinks
            .OrderBy(drink => drink.Name, StringComparer.OrdinalIgnoreCase)
            .Select(drink => new DrinkDto(drink.Id, drink.Slug, drink.Name, drink.Category, drink.Aliases))
            .ToList());

    public async Task<IReadOnlyList<CupDto>> GetListAsync(string subject, CancellationToken cancellationToken)
    {
        if (await members.FindIdAsync(subject, cancellationToken) is not { } id
            || await members.LoadAsync(id, cancellationToken) is not { } member)
        {
            return [];
        }

        return await ToDtosAsync(member.GetRanked(), cancellationToken);
    }

    public Task<LogCupResult> LogAsync(string subject, LogCupCommand command, CancellationToken cancellationToken)
    {
        var note = Clean(command.Note);
        var customDrink = Clean(command.CustomDrink);
        if (!IsValid(command.PlaceId, command.RecipeId, command.DrinkId, customDrink, command.Reaction, note)
            || !AreValid(command.QuickNotes))
        {
            throw new RefusedException(RefusalReason.Invalid, "Choose a drink or a recipe and a reaction, and keep the note short.");
        }

        return TableStorage.RetryAsync(
            () => TryLogAsync(subject, command, note, customDrink, cancellationToken),
            cancellationToken);
    }

    private async Task<LogCupResult> TryLogAsync(
        string subject,
        LogCupCommand command,
        string? note,
        string? customDrink,
        CancellationToken cancellationToken)
    {
        var member = await members.LoadAsync(subject, cancellationToken);
        Drink? drink = null;
        IReadOnlyList<AddOn> addOns = [];
        if (command.RecipeId is { } recipeId)
        {
            if (!(await FindRecipesAsync([recipeId], cancellationToken)).ContainsKey(recipeId))
            {
                throw new RefusedException(RefusalReason.NotFound, "This recipe is not available.");
            }
        }
        else
        {
            if (!(await FindPlacesAsync([command.PlaceId!.Value], cancellationToken)).ContainsKey(command.PlaceId.Value))
            {
                throw new RefusedException(RefusalReason.NotFound, "This place is not available.");
            }

            if (!TryFindDrink(command.DrinkId, customDrink, out drink, out var typed)
                || !StartingLists.AreValid(command.AddOns ?? []))
            {
                throw new RefusedException(RefusalReason.Invalid, "Choose a drink.");
            }

            addOns = command.AddOns is { Count: > 0 } chosen ? chosen : typed;
        }

        customDrink = drink is null ? customDrink : null;
        if (CountToday(member) >= CupsPerDay)
        {
            throw new RefusedException(RefusalReason.DailyLimit, $"You can log {CupsPerDay} cups a day. Come back tomorrow.");
        }

        var ranked = member.GetRanked();
        ranked.RemoveAll(cup => IsSame(cup, command.PlaceId, command.RecipeId, drink?.Id, customDrink));

        var band = ranked.Where(cup => cup.Reaction == command.Reaction).ToList();
        var answers = command.Comparisons ?? [];
        var step = RankingRules.Place(band.ConvertAll(cup => cup.Id), answers);
        if (step.CompareWith is { } otherId && !command.SaveFirst)
        {
            var other = await ToDtosAsync([band.Single(cup => cup.Id == otherId)], cancellationToken);
            return new LogCupResult(other[0], step.Accepted, null, ranked.Count);
        }

        var saved = new CheckIn
        {
            PlaceId = command.PlaceId,
            RecipeId = command.RecipeId,
            DrinkId = drink?.Id,
            CustomDrink = customDrink,
            AddOns = addOns,
            Reaction = command.Reaction,
            Note = note,
            QuickNotes = command.QuickNotes ?? [],
            IsPrivate = command.IsPrivate,
            Comparisons = Kept(answers, step),
            CreatedAt = UtcNow,
        };
        return await PutInPlaceAsync(member, ranked, band, saved, step, Change.Add(Members.CupKey(saved.Id), saved), cancellationToken);
    }

    public Task<LogCupResult?> CompareAsync(
        string subject,
        Guid cupId,
        IReadOnlyList<ComparisonAnswer> answers,
        CancellationToken cancellationToken) =>
        TableStorage.RetryAsync(
            async () =>
            {
                var member = await members.LoadAsync(subject, cancellationToken);
                var ranked = member.GetRanked();
                if (ranked.Find(cup => cup.Id == cupId) is not { } cup)
                {
                    return null;
                }

                ranked.Remove(cup);
                var band = ranked.Where(other => other.Reaction == cup.Reaction).ToList();
                var step = RankingRules.Place(band.ConvertAll(other => other.Id), answers);
                cup.Comparisons = Kept(answers, step);
                return await PutInPlaceAsync(member, ranked, band, cup, step, Change.Put(Members.CupKey(cup.Id), cup), cancellationToken);
            },
            cancellationToken);

    private static List<Comparison> Kept(IReadOnlyList<ComparisonAnswer> answers, PlacingStep step) =>
        answers.Take(step.Accepted).Select(answer => new Comparison(answer.OtherId, answer.Result)).ToList();

    /// <param name="ranked">Everything on the list without the cup, which changes here.</param>
    /// <param name="band">The cups of it with the same reaction, best first.</param>
    private async Task<LogCupResult> PutInPlaceAsync(
        Member member,
        List<CheckIn> ranked,
        List<CheckIn> band,
        CheckIn cup,
        PlacingStep step,
        Change change,
        CancellationToken cancellationToken)
    {
        band.Insert(step.Position, cup);
        ranked = [.. ranked.Where(other => other.Reaction != cup.Reaction), .. band];
        await SaveAsync(member, ranked, [change], cancellationToken);

        var asked = band.Find(other => other.Id == step.CompareWith);
        var dtos = await ToDtosAsync(asked is null ? [cup] : [cup, asked], cancellationToken);
        return new LogCupResult(dtos.ElementAtOrDefault(1), step.Accepted, dtos[0], ranked.Count);
    }

    public Task<ImportCupsResult> ImportAsync(
        string subject,
        ImportCupsCommand command,
        CancellationToken cancellationToken)
    {
        var cups = command.Cups ?? [];
        return cups.Count > CupsPerImport
            ? throw new RefusedException(RefusalReason.Invalid, $"Send up to {CupsPerImport} cups at a time.")
            : TableStorage.RetryAsync(() => TryImportAsync(subject, cups, cancellationToken), cancellationToken);
    }

    private async Task<ImportCupsResult> TryImportAsync(
        string subject,
        IReadOnlyList<GuestCup> cups,
        CancellationToken cancellationToken)
    {
        var member = await members.LoadAsync(subject, cancellationToken);
        var seen = member.Cups.Keys.ToHashSet();
        var places = await FindPlacesAsync(cups.Select(cup => cup.PlaceId).OfType<Guid>(), cancellationToken);
        var recipes = await FindRecipesAsync(cups.Select(cup => cup.RecipeId).OfType<Guid>(), cancellationToken);
        var allowance = CupsPerDay - CountToday(member);

        var added = new List<CheckIn>();
        var remaining = new List<Guid>();
        var kinds = new HashSet<(Guid PlaceOrRecipe, Guid? Drink, string Custom)>();
        foreach (var cup in cups)
        {
            // The name counts when the drink has left the list since the cup was logged.
            var isListed = StartingLists.AllDrinks.Any(option => option.Id == cup.DrinkId);
            var (note, customDrink) = (Clean(cup.Note), isListed ? null : Clean(cup.CustomDrink));
            var drinkId = customDrink is null ? cup.DrinkId : null;
            Drink? drink = null;
            IReadOnlyList<AddOn> addOns = [];

            // Skips cups that can never be added, such as at a place that has closed, a drink that is in this request
            // twice, and cups that are already here. A repeated request must skip the same ones, so the order matters.
            if (cup.Id == Guid.Empty
                || !IsValid(cup.PlaceId, cup.RecipeId, drinkId, customDrink, cup.Reaction, note)
                || (cup.RecipeId is { } recipeId && !recipes.ContainsKey(recipeId))
                || (cup.PlaceId is { } placeId
                    && (!places.ContainsKey(placeId) || !TryFindDrink(drinkId, customDrink, out drink, out addOns)))
                || !kinds.Add(((cup.RecipeId ?? cup.PlaceId)!.Value, drink?.Id, drink is null ? SearchText.From(customDrink) : string.Empty))
                || !seen.Add(cup.Id))
            {
                continue;
            }

            if (added.Count >= allowance)
            {
                remaining.Add(cup.Id);
                continue;
            }

            added.Add(new CheckIn
            {
                Id = cup.Id,
                PlaceId = cup.PlaceId,
                RecipeId = cup.RecipeId,
                DrinkId = drink?.Id,
                CustomDrink = drink is null ? customDrink : null,
                AddOns = cup.PlaceId is not null && cup.AddOns is { Count: > 0 } chosen && StartingLists.AreValid(chosen) ? chosen : addOns,
                Reaction = cup.Reaction,
                Note = note,
                QuickNotes = cup.QuickNotes is not null && AreValid(cup.QuickNotes) ? cup.QuickNotes : [],
                IsPrivate = cup.IsPrivate,
                Price = cup.PlaceId is not null && IsValidPrice(cup.Price) ? cup.Price : null,
                CreatedAt = UtcNow,
            });
        }

        if (added.Count == 0)
        {
            return new ImportCupsResult(0, remaining);
        }

        var ranked = member.GetRanked();
        ranked.RemoveAll(cup =>
            added.Exists(other => IsSame(other, cup.PlaceId, cup.RecipeId, cup.DrinkId, cup.CustomDrink)));
        RankingRules.ScoreAll(added);
        await SaveAsync(
            member,
            ranked.Concat(added).OrderByDescending(cup => cup.PersonalScore).ToList(),
            added.ConvertAll(cup => Change.Add(Members.CupKey(cup.Id), cup)),
            cancellationToken);
        return new ImportCupsResult(added.Count, remaining);
    }

    public Task<bool> SetPriceAsync(
        string subject,
        Guid cupId,
        decimal? price,
        CancellationToken cancellationToken)
    {
        if (!IsValidPrice(price))
        {
            throw new RefusedException(
                RefusalReason.Invalid,
                $"Enter a price from RM {CheckIn.MinPrice:0.00} to RM {CheckIn.MaxPrice:0}.");
        }

        return TableStorage.RetryAsync(
            async () =>
            {
                var member = await members.LoadAsync(subject, cancellationToken);
                if (member.Cups.GetValueOrDefault(cupId) is not { } cup)
                {
                    return false;
                }

                if (cup.PlaceId is null)
                {
                    throw new RefusedException(RefusalReason.Invalid, "A home brew has no price.");
                }

                cup.Price = price;
                await SaveAsync(member, member.GetRanked(), [Change.Put(Members.CupKey(cup.Id), cup)], cancellationToken);
                return true;
            },
            cancellationToken);
    }

    public async Task<bool> RemoveAsync(string subject, Guid cupId, CancellationToken cancellationToken)
    {
        var removed = await TableStorage.RetryAsync(
            async () =>
            {
                var member = await members.LoadAsync(subject, cancellationToken);
                var ranked = member.GetRanked();
                if (ranked.Find(cup => cup.Id == cupId) is not { } chosen)
                {
                    return [];
                }

                ranked.Remove(chosen);
                var same = member.Cups.Values
                    .Where(cup => IsSame(cup, chosen.PlaceId, chosen.RecipeId, chosen.DrinkId, chosen.CustomDrink))
                    .ToList();
                await SaveAsync(
                    member,
                    ranked,
                    [
                        .. same.Select(cup => Change.Delete(Members.CupKey(cup.Id))),
                        .. same.Select(cup => cup.PhotoId).OfType<Guid>().Select(id => Change.Delete(Members.PhotoKey(id))),
                    ],
                    cancellationToken);
                return same;
            },
            cancellationToken);
        await photoFiles.DeleteAsync(removed.Select(cup => cup.PhotoId).OfType<Guid>(), cancellationToken);
        return removed.Count > 0;
    }

    public async Task<AddPlaceResult> AddPlaceAsync(
        string subject,
        AddPlaceCommand command,
        CancellationToken cancellationToken)
    {
        var name = Clean(command.Name);
        var address = Clean(command.Address);
        var searchText = SearchText.From(name);
        var hasPosition = command.Latitude is not null && command.Longitude is not null;
        if (searchText.Length == 0
            || name!.Length > 200
            || address?.Length > 500
            || !Enum.IsDefined(command.Kind)
            || KlangValley.IsOutside(command.Latitude, command.Longitude, address))
        {
            throw new RefusedException(RefusalReason.Invalid, "Give the place a name and an area. Only places in Klang Valley for now.");
        }

        var area = StartingLists.FindArea(command.AreaSlug)
            ?? throw new RefusedException(RefusalReason.Invalid, "Choose an area.");

        Profile? addedBy = null;
        (double Latitude, double Longitude)? street = null;
        return await TableStorage.RetryAsync(
            async () =>
            {
                // Of two people adding the same place at once, the second meets a changed guard and then sees the first one's.
                var guard = await catalogue.GuardAsync(Catalogue.PlacePartition, cancellationToken);
                var places = (await catalogue.Places.RefreshAsync(cancellationToken)).Values.Select(row => row.Value).ToList();
                var isSame = new SamePlace(name, area.Slug, address, command.Latitude, command.Longitude);
                var listed = places.Where(place => place.Status is PlaceStatus.Active or PlaceStatus.Pending).ToList();
                if (listed.Find(isSame.Is) is { } same)
                {
                    return new AddPlaceResult(null, [PlaceSummaryDto.From(same)], IsSame: true);
                }

                var similar = command.IsDifferent ? [] : FindSimilar(listed, isSame, searchText, area.Slug, command);
                if (similar.Count > 0)
                {
                    return new AddPlaceResult(null, similar);
                }

                // Counted and looked up once, also when saving the place takes another try.
                if (addedBy is null)
                {
                    addedBy = await CountPlaceAsync(subject, cancellationToken);
                    street = hasPosition ? null : await streets.FindMiddleAsync(name, address, area.Slug, cancellationToken);
                }

                var slugName = SearchText.Slug(name);
                var slug = $"{(slugName.Length > 0 ? slugName : "cafe")}-{area.Slug}";
                if (places.Exists(place => place.Slug == slug))
                {
                    slug = $"{slug}-{Guid.NewGuid().ToString("N")[..6]}";
                }

                var added = new Place
                {
                    Id = Guid.CreateVersion7(),
                    Slug = slug,
                    Name = name,
                    SearchText = searchText,
                    Kind = command.Kind,
                    Status = addedBy.Role >= ProfileRole.Moderator ? PlaceStatus.Active : PlaceStatus.Pending,
                    AreaSlug = area.Slug,
                    Address = address,
                    Latitude = hasPosition ? command.Latitude : street?.Latitude,
                    Longitude = hasPosition ? command.Longitude : street?.Longitude,
                    IsStreetPosition = street is not null,
                    CreatedByProfileId = addedBy.Id,
                    CreatedAt = UtcNow,
                    UpdatedAt = UtcNow,
                };
                await catalogue.SaveAsync(
                    Catalogue.PlacePartition,
                    [guard, Change.Add(Catalogue.Key(added.Id), added)],
                    cancellationToken);
                await catalogue.Places.RefreshAsync(cancellationToken);
                return new AddPlaceResult(PlaceSummaryDto.From(added), []);
            },
            cancellationToken);
    }

    /// <summary>Counts toward today's limit, or refuses. Moderators have no limit. Returns the person's profile.</summary>
    private Task<Profile> CountPlaceAsync(string subject, CancellationToken cancellationToken) => TableStorage.RetryAsync(
        async () =>
        {
            var member = await members.LoadAsync(subject, cancellationToken);
            var state = member.StateFor(UtcNow);
            if (state.PlacesAdded >= PlacesPerDay && member.Profile.Role < ProfileRole.Moderator)
            {
                throw new RefusedException(RefusalReason.DailyLimit, $"You can add {PlacesPerDay} places a day. Come back tomorrow.");
            }

            await members.SaveAsync(
                member,
                state with { PlacesAdded = state.PlacesAdded + 1 },
                [],
                cupsChanged: false,
                cancellationToken);
            return member.Profile;
        },
        cancellationToken);

    /// <summary>Alike names within 50 metres, or in the same area when either has no position. The same name anywhere.</summary>
    private static List<PlaceSummaryDto> FindSimilar(
        IEnumerable<Place> places,
        SamePlace added,
        string searchText,
        string areaSlug,
        AddPlaceCommand command)
    {
        var (latitude, longitude) = (command.Latitude, command.Longitude);
        var similarity = new WordSimilarity(searchText);
        return places
            .Where(place => (place.ChainSlug is null && added.HasNameOf(place))
                || (latitude is null || longitude is null || place.Latitude is null || place.IsStreetPosition
                    ? place.AreaSlug == areaSlug
                    : Math.Abs(place.Latitude.Value - latitude.Value) < NearbyDegrees
                        && Math.Abs(place.Longitude!.Value - longitude.Value) < NearbyDegrees))
            .Select(place => (Place: place, Likeness: similarity.To(place.SearchText)))
            .Where(match => match.Likeness >= SimilarName)
            .OrderByDescending(match => match.Likeness)
            .Take(5)
            .Select(match => PlaceSummaryDto.From(match.Place))
            .ToList();
    }

    /// <summary>Places that cups can be logged at, of these.</summary>
    private async Task<IReadOnlyDictionary<Guid, Place>> FindPlacesAsync(
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken) =>
        await FindAsync(
            catalogue.Places,
            ids,
            place => place.Status is PlaceStatus.Active or PlaceStatus.Pending,
            cancellationToken);

    private async Task<IReadOnlyDictionary<Guid, Recipe>> FindRecipesAsync(
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken) =>
        await FindAsync(catalogue.Recipes, ids, recipe => recipe.Status == RecipeStatus.Live, cancellationToken);

    /// <summary>Looks again for anything that is missing, as it may have been added a moment ago.</summary>
    private static async Task<IReadOnlyDictionary<Guid, T>> FindAsync<T>(
        PartitionCache<T> cache,
        IEnumerable<Guid> ids,
        Func<T, bool> isWanted,
        CancellationToken cancellationToken)
    {
        var wanted = ids.ToHashSet();
        var found = Pick(await cache.GetAsync(cancellationToken));
        return found.Count == wanted.Count ? found : Pick(await cache.RefreshAsync(cancellationToken));

        Dictionary<Guid, T> Pick(IReadOnlyDictionary<Guid, Row<T>> rows) => wanted
            .Where(id => rows.TryGetValue(id, out var row) && isWanted(row.Value))
            .ToDictionary(id => id, id => rows[id].Value);
    }

    private int CountToday(Member member)
    {
        var startOfToday = Member.StartOfDay(UtcNow);
        return member.Cups.Values.Count(cup => cup.CreatedAt >= startOfToday);
    }

    /// <summary>A place with one drink, or a recipe alone.</summary>
    private static bool IsValid(
        Guid? placeId,
        Guid? recipeId,
        Guid? drinkId,
        string? customDrink,
        Reaction reaction,
        string? note) =>
        !(note?.Length > CheckIn.NoteMaxLength)
        && !(customDrink?.Length > CheckIn.CustomDrinkMaxLength)
        && (recipeId is null
            ? placeId is not null && drinkId is null != customDrink is null
            : placeId is null && drinkId is null && customDrink is null)
        && Enum.IsDefined(reaction);

    private static bool AreValid(IReadOnlyList<QuickNote>? notes) =>
        notes is null
        || (notes.Count <= CheckIn.MaxQuickNotes && notes.All(Enum.IsDefined) && notes.Distinct().Count() == notes.Count);

    private static bool IsValidPrice(decimal? price) =>
        price is null
        || (price >= CheckIn.MinPrice && price <= CheckIn.MaxPrice && decimal.Round(price.Value, 2) == price);

    /// <summary>
    /// A typed drink that is on the list under any of its names counts as that drink.
    /// Finds null when it is not on the list and stays as typed.
    /// </summary>
    /// <param name="addOns">What was typed along with the drink.</param>
    private static bool TryFindDrink(Guid? drinkId, string? customDrink, out Drink? drink, out IReadOnlyList<AddOn> addOns)
    {
        addOns = [];
        if (drinkId is not null)
        {
            drink = StartingLists.AllDrinks.FirstOrDefault(option => option.Id == drinkId);
            return drink is not null;
        }

        var found = StartingLists.Read(customDrink);
        drink = found?.Drink;
        addOns = found?.AddOns ?? [];
        return SearchText.From(customDrink).Length > 0;
    }

    private static bool IsSame(CheckIn cup, Guid? placeId, Guid? recipeId, Guid? drinkId, string? customDrink) =>
        cup.PlaceId == placeId
        && cup.RecipeId == recipeId
        && cup.DrinkId == drinkId
        && SearchText.From(cup.CustomDrink) == SearchText.From(customDrink);

    /// <param name="ranked">Everything on the list. The cups of each band must already be best first.</param>
    private async Task SaveAsync(
        Member member,
        List<CheckIn> ranked,
        IReadOnlyCollection<Change> changes,
        CancellationToken cancellationToken)
    {
        RankingRules.ScoreAll(ranked);
        await members.SaveAsync(
            member,
            member.State with { Ranked = ranked.OrderBy(cup => cup.PersonalRank).Select(cup => cup.Id).ToList() },
            changes,
            cupsChanged: true,
            cancellationToken);
    }

    private static string? Clean(string? text) => text?.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    /// <summary>The cups must have their scores.</summary>
    private async Task<IReadOnlyList<CupDto>> ToDtosAsync(List<CheckIn> cups, CancellationToken cancellationToken)
    {
        // A cup keeps its names after its place closes or its recipe is taken down.
        var places = await FindAsync(catalogue.Places, cups.Select(cup => cup.PlaceId).OfType<Guid>(), _ => true, cancellationToken);
        var recipes = await FindAsync(catalogue.Recipes, cups.Select(cup => cup.RecipeId).OfType<Guid>(), _ => true, cancellationToken);
        return cups.ConvertAll(cup =>
        {
            var place = places.GetValueOrDefault(cup.PlaceId ?? Guid.Empty);
            var drink = StartingLists.AllDrinks.FirstOrDefault(drink => drink.Id == cup.DrinkId);
            var recipe = recipes.GetValueOrDefault(cup.RecipeId ?? Guid.Empty);
            return new CupDto(
                cup.Id,
                cup.PlaceId,
                place?.Name,
                place is null ? null : StartingLists.AreaName(place.AreaSlug),
                (recipe?.Status == RecipeStatus.Removed ? "Home brew" : recipe?.Title) ?? drink?.Name ?? cup.CustomDrink!,
                cup.RecipeId is null ? drink?.Category ?? DrinkCategory.Other : null,
                cup.Reaction,
                cup.PersonalScore!.Value,
                cup.PersonalRank!.Value,
                cup.Note,
                cup.IsPrivate,
                cup.CreatedAt,
                cup.Price,
                cup.RecipeId,
                cup.PhotoId,
                cup.AddOns,
                cup.QuickNotes);
        });
    }
}
