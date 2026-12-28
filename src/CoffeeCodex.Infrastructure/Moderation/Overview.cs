using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Moderation;

/// <summary>Works from the copies in memory, so sorting and searching read nothing but the reports.</summary>
internal sealed class Overview(Catalogue catalogue, Contributions contributions, Reports reports) : IOverview
{
    public async Task<OverviewPageDto<PlaceOverviewDto>> GetPlacesAsync(
        OverviewQuery<PlaceColumn> query,
        CancellationToken cancellationToken)
    {
        var (places, _, toRow) = await LoadPlacesAsync(cancellationToken);
        var rows = places.Values
            .Select(row => row.Value)
            .Where(Matches<Place>(query.Search, place => $"{place.SearchText} {SearchText.From(place.Name, StartingLists.AreaName(place.AreaSlug))}"))
            .Select(toRow);
        return ToPage(rows, query, row => row.Attention.Count > 0, row => row.Name, row => row.Id, query.Sort switch
        {
            PlaceColumn.Area => row => row.Area,
            PlaceColumn.Drinks => row => row.Drinks,
            PlaceColumn.Cups => row => row.Cups,
            PlaceColumn.Position => row => row.HasPosition,
            PlaceColumn.Status => row => row.Status.ToString(),
            PlaceColumn.Added => row => row.CreatedAt,
            PlaceColumn.Updated => row => row.UpdatedAt,
            _ => row => row.Name,
        });
    }

    public async Task<PlaceDetailDto?> GetPlaceAsync(Guid id, CancellationToken cancellationToken)
    {
        var (places, twins, toRow) = await LoadPlacesAsync(cancellationToken);
        if (places.GetValueOrDefault(id)?.Value is not { } place)
        {
            return null;
        }

        return new PlaceDetailDto(
            toRow(place),
            place.Latitude,
            place.Longitude,
            place.IsStreetPosition,
            place.OsmId,
            twins[id]
                .Select(twin => new PlaceTwinDto(
                    toRow(twin),
                    twin.Latitude,
                    twin.Longitude,
                    Metres(place, twin),
                    place.IsStreetPosition || twin.IsStreetPosition))
                .OrderBy(twin => twin.Metres ?? int.MaxValue)
                .ThenBy(twin => twin.Place.Id)
                .ToList());
    }

    private async Task<(IReadOnlyDictionary<Guid, Row<Place>> Places, ILookup<Guid, Place> Twins, Func<Place, PlaceOverviewDto> ToRow)> LoadPlacesAsync(
        CancellationToken cancellationToken)
    {
        var places = await catalogue.Places.RefreshAsync(cancellationToken);
        var menus = await catalogue.Menus.RefreshAsync(cancellationToken);
        var people = await contributions.Rows.RefreshAsync(cancellationToken);
        var reported = await GetReportedAsync(ReportTarget.Place, cancellationToken);
        var cups = people.Values
            .SelectMany(person => person.Value.Places)
            .GroupBy(place => place.PlaceId, place => place.Cups)
            .ToDictionary(place => place.Key, place => place.Sum());
        var twins = FindTwins(places.Values.Select(row => row.Value));
        return (places, twins, ToRow);

        PlaceOverviewDto ToRow(Place place) => new(
            place.Id,
            place.Name,
            StartingLists.AreaName(place.AreaSlug),
            place.Address,
            CountDrinks(place),
            cups.GetValueOrDefault(place.Id),
            HasPosition(place),
            place.Status,
            place.CreatedAt,
            place.UpdatedAt,
            GetAttention(place).ToList());

        int CountDrinks(Place place) =>
            (menus.GetValueOrDefault(place.Id)
                ?? (place.ChainSlug is null ? null : menus.GetValueOrDefault(MenuService.ChainId(place.ChainSlug))))?.Value.Drinks.Count ?? 0;

        IEnumerable<Attention> GetAttention(Place place)
        {
            if (reported.Contains(place.Id))
            {
                yield return Attention.Reported;
            }

            // Nobody finds these anymore, so the rest does not matter.
            if (!IsShown(place))
            {
                yield break;
            }

            if (!HasPosition(place))
            {
                yield return Attention.NoPosition;
            }

            if (KlangValley.IsOutside(place.Latitude, place.Longitude, place.Address))
            {
                yield return Attention.OutsideKlangValley;
            }

            if (twins.Contains(place.Id))
            {
                yield return Attention.MaybeTwice;
            }
        }
    }

    public async Task<OverviewPageDto<RecipeOverviewDto>> GetRecipesAsync(
        OverviewQuery<RecipeColumn> query,
        CancellationToken cancellationToken)
    {
        var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
        var reported = await GetReportedAsync(ReportTarget.Recipe, cancellationToken);
        var rows = recipes.Values
            .Select(row => row.Value)
            .Where(recipe => recipe.Status != RecipeStatus.Removed)
            .Where(Matches<Recipe>(query.Search, recipe => SearchText.From(recipe.Title, recipe.Author.Name)))
            .Select(recipe => new RecipeOverviewDto(
                recipe.Id,
                recipe.Title,
                recipe.Author.Name,
                recipe.HomeBrews,
                recipe.Status,
                recipe.CreatedAt,
                recipe.UpdatedAt,
                GetAttention(recipe).ToList()));

        return ToPage(rows, query, row => row.Attention.Count > 0, row => row.Name, row => row.Id, query.Sort switch
        {
            RecipeColumn.Author => row => row.Author,
            RecipeColumn.Brews => row => row.Brews,
            RecipeColumn.Status => row => row.Status.ToString(),
            RecipeColumn.Added => row => row.CreatedAt,
            RecipeColumn.Updated => row => row.UpdatedAt,
            _ => row => row.Name,
        });

        IEnumerable<Attention> GetAttention(Recipe recipe)
        {
            if (reported.Contains(recipe.Id))
            {
                yield return Attention.Reported;
            }

            if (recipe.NeedsReview())
            {
                yield return recipe.Status == RecipeStatus.Pending ? Attention.WaitsForApproval
                    : recipe.Images.Exists(image => !image.IsApproved) ? Attention.NewPictures
                    : Attention.Changed;
            }
        }
    }

    private async Task<HashSet<Guid>> GetReportedAsync(ReportTarget target, CancellationToken cancellationToken) =>
        (await reports.GetOpenAsync(cancellationToken))
            .Where(report => report.Target == target)
            .Select(report => report.TargetId)
            .ToHashSet();

    private static bool HasPosition(Place place) => place is { Latitude: not null, Longitude: not null };

    private static bool IsShown(Place place) => place.Status is PlaceStatus.Active or PlaceStatus.Pending;

    private static int? Metres(Place place, Place other) =>
        place is { Latitude: { } latitude, Longitude: { } longitude } && other is { Latitude: { } otherLatitude, Longitude: { } otherLongitude }
            ? (int)Math.Round(MapPlace.DistanceKm(latitude, longitude, otherLatitude, otherLongitude) * 1000)
            : null;

    /// <summary>For each place the others that may be the same, by the rule that refuses a cafe that is already listed.</summary>
    private static ILookup<Guid, Place> FindTwins(IEnumerable<Place> places)
    {
        var sameNames = places
            .Where(IsShown)
            .Select(place => (Place: place, Same: new SamePlace(
                place.Name,
                place.AreaSlug,
                place.Address,
                place.IsStreetPosition ? null : place.Latitude,
                place.IsStreetPosition ? null : place.Longitude)))
            .GroupBy(place => place.Same.NameKey)
            .Select(group => group.ToList())
            .Where(group => group.Count > 1);
        var pairs = new List<(Place One, Place Other)>();
        foreach (var group in sameNames)
        {
            for (var first = 0; first < group.Count; first++)
            {
                for (var second = first + 1; second < group.Count; second++)
                {
                    var (one, other) = (group[first].Place, group[second].Place);
                    if (!one.DifferentFrom.Contains(other.Id) && !other.DifferentFrom.Contains(one.Id) && group[first].Same.Is(other))
                    {
                        pairs.Add((one, other));
                        pairs.Add((other, one));
                    }
                }
            }
        }

        return pairs.ToLookup(pair => pair.One.Id, pair => pair.Other);
    }

    private static Func<T, bool> Matches<T>(string? search, Func<T, string> getText)
    {
        var words = SearchText.From(search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return item => words.Length == 0 || (getText(item) is var text && Array.TrueForAll(words, word => text.Contains(word, StringComparison.Ordinal)));
    }

    private static OverviewPageDto<TRow> ToPage<TRow, TColumn>(
        IEnumerable<TRow> rows,
        OverviewQuery<TColumn> query,
        Func<TRow, bool> needsAttention,
        Func<TRow, string> getName,
        Func<TRow, Guid> getId,
        Func<TRow, object> getSort)
        where TColumn : struct, Enum
    {
        var all = rows.ToList();
        var attention = all.FindAll(row => needsAttention(row));
        var shown = query.NeedsAttention ? attention : all;
        var sorted = query.Descending ? shown.OrderByDescending(getSort, Order) : shown.OrderBy(getSort, Order);
        var page = Math.Clamp(query.Page, 1, Math.Max(1, (shown.Count + query.PageSize - 1) / query.PageSize));
        return new OverviewPageDto<TRow>(
            sorted.ThenBy(getName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(getId)
                .Skip((page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToList(),
            page,
            query.PageSize,
            shown.Count,
            attention.Count);
    }

    private static Comparer<object> Order { get; } = Comparer<object>.Create((one, other) =>
        one is string text ? StringComparer.OrdinalIgnoreCase.Compare(text, other) : Comparer<object>.Default.Compare(one, other));
}
