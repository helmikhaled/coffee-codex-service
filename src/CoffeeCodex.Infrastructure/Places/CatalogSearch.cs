using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Places;

internal sealed class CatalogSearch(Catalogue catalogue, Contributions contributions, TimeProvider timeProvider) : ICatalogSearch
{
    private const int PlaceLimit = 30;
    private const int OtherLimit = 8;
    private const int DrinkPlaceLimit = 12;
    private const int AskLimit = 3;
    private const int LatestLimit = 12;
    private const double NearbyKm = 10;
    private const int RecentCupDays = 90;
    private const int RecentMenuMonths = 6;

    /// <summary>How alike a misspelt query must be. "seng haut" to "seng huat" is about 0.6.</summary>
    private const double TypoThreshold = 0.45;

    public Task<IReadOnlyList<AreaDto>> GetAreasAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AreaDto>>(StartingLists.Areas
            .OrderBy(area => area.Name, StringComparer.OrdinalIgnoreCase)
            .Select(area => new AreaDto(area.Slug, area.Name))
            .ToList());

    public async Task<SearchResultsDto> SearchAsync(CatalogQuery query, CancellationToken cancellationToken)
    {
        var text = SearchText.From(query.Text);
        var phrase = string.Join(' ', text[..Math.Min(text.Length, 80)].Trim().Split(' ').Take(8));

        // Only the person who is adding a cup sees pending places, and may have just added one.
        var rows = query.IncludePending
            ? await catalogue.Places.RefreshAsync(cancellationToken)
            : await catalogue.Places.GetAsync(cancellationToken);
        var places = rows.Values.Select(row => row.Value)
            .Where(place => place.Status == PlaceStatus.Active || (query.IncludePending && place.Status == PlaceStatus.Pending));
        if (!string.IsNullOrWhiteSpace(query.Area))
        {
            places = places.Where(place => place.AreaSlug == query.Area || StartingLists.FindArea(place.AreaSlug)?.Parent == query.Area);
        }

        var (foundPlaces, placeTotal) = Find(
            phrase,
            places.Select(place => new Candidate<Place>(
                place.Id,
                place.Name,
                $"{place.SearchText} {StartingLists.AreaName(place.AreaSlug).ToLowerInvariant()}",
                place)),
            PlaceLimit);
        var placeRows = foundPlaces.ConvertAll(PlaceSummaryDto.From);
        if (phrase.Length == 0)
        {
            return new SearchResultsDto(placeRows, placeTotal, [], []);
        }

        // "Iced oat latte" is a latte, although none of its names has these words.
        List<Drink> drinks = StartingLists.Read(phrase) is { AddOns.Count: > 0 } read
            ? [read.Drink]
            : Find(
                phrase,
                StartingLists.AllDrinks.Select(drink => new Candidate<Drink>(drink.Id, drink.Name, drink.SearchText, drink)),
                OtherLimit).Rows;
        var (recipes, _) = Find(
            phrase,
            (await catalogue.Recipes.GetAsync(cancellationToken)).Values
                .Select(row => row.Value)
                .Where(recipe => recipe.Status == RecipeStatus.Live)
                .Select(recipe => new Candidate<Recipe>(recipe.Id, recipe.Title, recipe.Title.ToLowerInvariant(), recipe)),
            OtherLimit);

        return new SearchResultsDto(
            placeRows,
            placeTotal,
            drinks.ConvertAll(DrinkSummaryDto.From),
            recipes.ConvertAll(recipe => new RecipeMatchDto(recipe.Id, recipe.Title)));
    }

    public async Task<DrinkPlacesDto?> FindForDrinkAsync(string slug, DrinkPlacesQuery query, CancellationToken cancellationToken)
    {
        // An address such as /drinks/iced-latte leads to the latte.
        if ((StartingLists.AllDrinks.FirstOrDefault(drink => drink.Slug == slug)
            ?? StartingLists.Read(slug.Replace('-', ' '))?.Drink) is not { } drink)
        {
            return null;
        }

        var from = query is { Latitude: { } latitude, Longitude: { } longitude } ? (latitude, longitude) : ((double, double)?)null;
        var isAnywhere = from is null && string.IsNullOrWhiteSpace(query.Area);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var menus = await catalogue.Menus.GetAsync(cancellationToken);
        var nearby = (await catalogue.Places.GetAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(place => place.Status == PlaceStatus.Active)
            .Select(place => (
                Place: place,
                Km: from is var (fromLatitude, fromLongitude) && place is { Latitude: { } placeLatitude, Longitude: { } placeLongitude }
                    ? MapPlace.DistanceKm(fromLatitude, fromLongitude, placeLatitude, placeLongitude)
                    : (double?)null))
            .Where(found => from is not null
                ? found.Km <= NearbyKm
                : isAnywhere || found.Place.AreaSlug == query.Area || StartingLists.FindArea(found.Place.AreaSlug)?.Parent == query.Area)
            .Select(found => new Found(
                found.Place,
                found.Km,
                found.Place.Drinks.Find(rating => rating.DrinkId == drink.Id),
                found.Place.Served.Find(served => served.DrinkId == drink.Id),
                FindMenu(menus, found.Place),
                drink.Id))
            .Where(found => found.Served?.IsGone != true)
            .ToList();
        var places = nearby
            .Where(found => found.IsServed)
            .OrderByDescending(found => found.Rating?.Score ?? -1)
            .ThenBy(found => found.Doubt(now))
            .ThenBy(found => found.Km ?? 0)
            .ThenByDescending(found => found.LastKnownAt)
            .ThenBy(found => found.Place.Name, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(found => found.Place.Id)
            .DistinctBy(found => found.IsOnlyOnChainMenu ? found.Place.ChainSlug : Catalogue.Key(found.Place.Id))
            .Take(DrinkPlaceLimit)
            .Select(found => new DrinkPlaceDto(
                PlaceSummaryDto.From(found.Place),
                found.Rating?.Score,
                found.Rating?.Raters ?? 0,
                found.Km is { } km ? Rounded(km, found.Place.IsStreetPosition) : null,
                found.Served?.LastHadAt,
                found.Served?.HadBy ?? 0,
                found.Served?.SaidYes ?? 0,
                found.IsOnMenu ? found.Menu!.CheckedAt : null))
            .ToList();
        var ask = nearby
            .Where(found => !isAnywhere && !found.IsServed && found.Menu is null && found.Place.ChainSlug is null && MayServe(found.Place, drink))
            .OrderBy(found => found.Km ?? 0)
            .ThenBy(found => found.Place.Kind == PlaceKind.Other)
            .ThenBy(found => found.Place.Name, StringComparer.InvariantCultureIgnoreCase)
            .Take(AskLimit)
            .Select(found => PlaceSummaryDto.From(found.Place))
            .ToList();
        var recipes = (await catalogue.Recipes.GetAsync(cancellationToken)).Values
            .Select(row => row.Value)
            .Where(recipe => recipe.Status == RecipeStatus.Live && RecipeViews.FindDrinks(recipe).Any(made => made.Id == drink.Id))
            .OrderByDescending(recipe => recipe.CrowdScore ?? -1)
            .ThenBy(recipe => recipe.OwnerProfileId is not null)
            .ThenBy(recipe => recipe.OwnerProfileId is null ? recipe.DisplayOrder : 0)
            .ThenByDescending(recipe => recipe.CreatedAt)
            .Select(RecipeViews.ToSummary)
            .ToList();
        return new DrinkPlacesDto(DrinkSummaryDto.From(drink), places, recipes)
        {
            Ask = ask,
            About = new LocalText(drink.AboutEn, drink.AboutMs),
        };
    }

    public async Task<IReadOnlyList<LatestCupDto>> GetLatestCupsAsync(CancellationToken cancellationToken)
    {
        var places = await catalogue.Places.GetAsync(cancellationToken);
        var recipes = await catalogue.Recipes.GetAsync(cancellationToken);
        return (await contributions.Rows.GetAsync(cancellationToken)).Values
            .SelectMany(person => person.Value.Latest)
            .OrderByDescending(cup => cup.LoggedAt)
            .Select(cup => (
                Cup: cup,
                Place: places.GetValueOrDefault(cup.PlaceId ?? Guid.Empty)?.Value,
                Recipe: recipes.GetValueOrDefault(cup.RecipeId ?? Guid.Empty)?.Value,
                Drink: StartingLists.AllDrinks.FirstOrDefault(drink => drink.Id == cup.DrinkId)))
            .Where(found => found.Cup.RecipeId is null
                ? (found.Drink?.Name ?? found.Cup.CustomDrink) is not null && found.Place?.Status == PlaceStatus.Active
                : found.Recipe?.Status == RecipeStatus.Live)
            .Take(LatestLimit)
            .Select(found => new LatestCupDto(
                found.Drink?.Name ?? found.Cup.CustomDrink,
                found.Drink?.Slug,
                found.Place?.Id,
                found.Place?.Name,
                found.Place is null ? null : StartingLists.AreaName(found.Place.AreaSlug),
                found.Recipe?.Id,
                found.Recipe?.Title,
                found.Cup.Reaction,
                found.Cup.LoggedAt))
            .ToList();
    }

    /// <summary>Its own menu, or else that of its chain. One without drinks is a menu that we do not know.</summary>
    private static Menu? FindMenu(IReadOnlyDictionary<Guid, Row<Menu>> menus, Place place)
    {
        var own = menus.GetValueOrDefault(place.Id)?.Value;
        var menu = own?.Drinks.Count > 0 || place.ChainSlug is null
            ? own
            : menus.GetValueOrDefault(MenuService.ChainId(place.ChainSlug))?.Value;
        return menu?.Drinks.Count > 0 ? menu : null;
    }

    /// <summary>A guess from the kind of place, to know which ones to ask about.</summary>
    private static bool MayServe(Place place, Drink drink) => drink.Category switch
    {
        DrinkCategory.Kopitiam => place.Kind is PlaceKind.Kopitiam or PlaceKind.Mamak,
        DrinkCategory.EspressoMilk or DrinkCategory.Black or DrinkCategory.Matcha => place.Kind is PlaceKind.Specialty or PlaceKind.Other,
        _ => true,
    };

    /// <summary>All we know about a drink at one place.</summary>
    /// <summary>In half kilometres when only the street is known, as "under 100 m" would then be a guess.</summary>
    private static double Rounded(double km, bool isStreet) => isStreet ? Math.Max(1, Math.Round(km * 2)) / 2 : Math.Round(km, 1);

    private sealed record Found(Place Place, double? Km, DrinkRating? Rating, DrinkServed? Served, Menu? Menu, Guid DrinkId)
    {
        public bool IsOnMenu => Menu?.Drinks.Contains(DrinkId) == true;

        private bool IsKnownFromPeople => Rating is not null || Served is { LastHadAt: not null } or { SaidYes: > 0 };

        public bool IsServed => IsKnownFromPeople || IsOnMenu;

        /// <summary>When we last heard that it is served.</summary>
        public DateTime? LastKnownAt => Served?.LastHadAt ?? (IsOnMenu ? Menu!.CheckedAt : null);

        /// <summary>How sure we are that it is served, 0 being the surest: a recent cup or menu, an older one, one person or a chain's menu.</summary>
        public int Doubt(DateTime now)
        {
            var isOnOwnMenu = IsOnMenu && Place.ChainSlug is null;
            return Served?.LastHadAt >= now.AddDays(-RecentCupDays) || (isOnOwnMenu && Menu!.CheckedAt >= now.AddMonths(-RecentMenuMonths)) ? 0
                : Served is { LastHadAt: not null } or { SaidYes: > 1 } || isOnOwnMenu ? 1
                : 2;
        }

        public bool IsOnlyOnChainMenu => !IsKnownFromPeople && Place.ChainSlug is not null;
    }

    public async Task<PlaceSummaryDto?> GetPlaceAsync(Guid id, bool includePending, CancellationToken cancellationToken)
    {
        var place = (await catalogue.Places.GetAsync(cancellationToken)).GetValueOrDefault(id)
            ?? (await catalogue.Places.RefreshAsync(cancellationToken)).GetValueOrDefault(id);
        return place?.Value.Status == PlaceStatus.Active || (includePending && place?.Value.Status == PlaceStatus.Pending)
            ? PlaceSummaryDto.From(place!.Value)
            : null;
    }

    /// <summary>
    /// Finds text containing every word typed. Only when nothing does, it looks for near misses,
    /// which is slower and less precise.
    /// </summary>
    private static (List<T> Rows, int Total) Find<T>(
        string phrase,
        IEnumerable<Candidate<T>> source,
        int limit)
    {
        var candidates = source.ToList();
        var words = phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = candidates.FindAll(candidate => words.All(word => candidate.Text.Contains(word, StringComparison.Ordinal)));
        Func<Candidate<T>, double> rank = candidate =>
            phrase.Length > 0 && candidate.Text.StartsWith(phrase, StringComparison.Ordinal) ? 1 : 0;

        if (matches.Count == 0 && phrase.Length > 0)
        {
            var similarity = new WordSimilarity(phrase);
            var likeness = candidates.ToDictionary(candidate => candidate.Id, candidate => similarity.To(candidate.Text));
            matches = candidates.FindAll(candidate => likeness[candidate.Id] >= TypoThreshold);
            rank = candidate => likeness[candidate.Id];
        }

        var rows = matches
            .OrderByDescending(rank)
            .ThenBy(candidate => candidate.Name, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(candidate => candidate.Id)
            .Take(limit)
            .Select(candidate => candidate.Row)
            .ToList();
        return (rows, matches.Count);
    }

    private sealed record Candidate<T>(Guid Id, string Name, string Text, T Row);
}
