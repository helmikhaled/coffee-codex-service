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
        var places = (await catalogue.Places.RefreshAsync(cancellationToken)).Values.Select(row => row.Value).ToList();
        var menus = await catalogue.Menus.RefreshAsync(cancellationToken);
        var people = await contributions.Rows.RefreshAsync(cancellationToken);
        var reported = await GetReportedAsync(ReportTarget.Place, cancellationToken);
        var cups = people.Values
            .SelectMany(person => person.Value.Places)
            .GroupBy(place => place.PlaceId, place => place.Cups)
            .ToDictionary(place => place.Key, place => place.Sum());
        var twice = FindMaybeTwice(places);

        var rows = places
            .Select(place => (Place: place, Area: StartingLists.AreaName(place.AreaSlug)))
            .Where(Matches<(Place Place, string Area)>(query.Search, found => $"{found.Place.SearchText} {SearchText.From(found.Place.Name, found.Area)}"))
            .Select(found => new PlaceOverviewDto(
                found.Place.Id,
                found.Place.Name,
                found.Area,
                found.Place.Address,
                CountDrinks(found.Place),
                cups.GetValueOrDefault(found.Place.Id),
                HasPosition(found.Place),
                found.Place.Status,
                found.Place.CreatedAt,
                found.Place.UpdatedAt,
                GetAttention(found.Place).ToList()));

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

        int CountDrinks(Place place) =>
            (menus.GetValueOrDefault(place.Id)
                ?? (place.ChainSlug is null ? null : menus.GetValueOrDefault(MenuService.ChainId(place.ChainSlug))))?.Value.Drinks.Count ?? 0;

        IEnumerable<Attention> GetAttention(Place place)
        {
            if (reported.Contains(place.Id))
            {
                yield return Attention.Reported;
            }

            // Nobody finds a closed cafe anymore, so the rest does not matter for it.
            if (place.Status == PlaceStatus.Closed)
            {
                yield break;
            }

            if (place.Status == PlaceStatus.Hidden)
            {
                yield return Attention.Hidden;
            }

            if (!HasPosition(place))
            {
                yield return Attention.NoPosition;
            }

            if (KlangValley.IsOutside(place.Latitude, place.Longitude, place.Address))
            {
                yield return Attention.OutsideKlangValley;
            }

            if (twice.Contains(place.Id))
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

    /// <summary>By the same rule that refuses a cafe that is already listed.</summary>
    private static HashSet<Guid> FindMaybeTwice(List<Place> places)
    {
        var found = new HashSet<Guid>();
        var sameNames = places
            .Where(place => place.Status is PlaceStatus.Active or PlaceStatus.Pending)
            .Select(place => (Place: place, Same: new SamePlace(
                place.Name,
                place.AreaSlug,
                place.Address,
                place.IsStreetPosition ? null : place.Latitude,
                place.IsStreetPosition ? null : place.Longitude)))
            .GroupBy(place => place.Same.NameKey)
            .Where(places => places.Count() > 1);
        foreach (var group in sameNames.Select(places => places.ToList()))
        {
            for (var first = 0; first < group.Count; first++)
            {
                for (var second = first + 1; second < group.Count; second++)
                {
                    if (group[first].Same.Is(group[second].Place))
                    {
                        found.Add(group[first].Place.Id);
                        found.Add(group[second].Place.Id);
                    }
                }
            }
        }

        return found;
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
