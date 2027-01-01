using CoffeeCodex.Application.Cups;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.ReadModels;

/// <summary>What one person's cups add to ratings, prices and counts. One row a person, so it is replaced as a whole.</summary>
internal sealed record Contribution(
    DateTime JoinedAt,
    int CupCount,
    IReadOnlyList<PlaceCups> Places,
    IReadOnlyDictionary<Guid, int> Recipes)
{
    /// <summary>The person's score for each recipe they brewed.</summary>
    public IReadOnlyDictionary<Guid, decimal> RecipeScores { get; init; } = new Dictionary<Guid, decimal>();

    /// <summary>One person cannot fill the list of latest cups.</summary>
    private const int LatestCups = 3;

    /// <summary>What anyone may see, newest first. A drink may be one that the person typed.</summary>
    public IReadOnlyList<LatestCup> Latest { get; init; } = [];

    /// <summary>When the person last had each drink at each place, for cups that anyone may see.</summary>
    public IReadOnlyList<DrinkHad> Had { get; init; } = [];

    public IReadOnlyList<DrinkAnswer> Answers { get; init; } = [];

    public bool IsModerator { get; init; }

    public ProfileStanding Standing { get; init; }

    /// <summary>For someone who deleted their account.</summary>
    public static Contribution None { get; } = new(default, 0, [], new Dictionary<Guid, int>());

    public static Contribution From(Member member)
    {
        var cups = member.Cups.Values;
        var visible = member.Profile.IsPrivate ? [] : cups.Where(cup => !cup.IsPrivate).ToList();
        var drinks = member.GetRanked()
            .Where(cup => cup.PlaceId is not null && cup.DrinkId is not null)
            .ToLookup(cup => cup.PlaceId, cup => new DrinkScore(cup.DrinkId!.Value, cup.PersonalScore!.Value));
        return new Contribution(
            member.Profile.CreatedAt,
            cups.Count(),
            cups.Where(cup => cup.PlaceId is not null)
                .GroupBy(cup => cup.PlaceId!.Value)
                .Select(place => new PlaceCups(
                    place.Key,
                    place.Where(cup => cup.Price is not null && cup.DrinkId is not null)
                        .GroupBy(cup => cup.DrinkId!.Value)
                        .Select(drink => drink.MaxBy(cup => cup.CreatedAt)!)
                        .Select(cup => new PaidPrice(cup.DrinkId!.Value, cup.Price!.Value, cup.CreatedAt))
                        .ToList())
                {
                    Cups = place.Count(),
                    Drinks = drinks[place.Key].ToList(),
                })
                .ToList(),
            cups.Where(cup => cup.RecipeId is not null)
                .GroupBy(cup => cup.RecipeId!.Value)
                .ToDictionary(recipe => recipe.Key, recipe => recipe.Count()))
        {
            RecipeScores = member.GetRanked()
                .Where(cup => cup.RecipeId is not null)
                .ToDictionary(cup => cup.RecipeId!.Value, cup => cup.PersonalScore!.Value),
            Latest = visible.Where(cup => cup.CustomDrink is null || (!member.Profile.IsLeftOut && TypedDrink.CanShow(cup.CustomDrink)))
                .OrderByDescending(cup => cup.CreatedAt)
                .Take(LatestCups)
                .Select(cup => new LatestCup(cup.PlaceId, cup.DrinkId, cup.RecipeId, cup.Reaction, cup.CreatedAt) { CustomDrink = cup.CustomDrink })
                .ToList(),
            Had = visible.Where(cup => cup.PlaceId is not null && cup.DrinkId is not null)
                .GroupBy(cup => (PlaceId: cup.PlaceId!.Value, DrinkId: cup.DrinkId!.Value), cup => cup.CreatedAt)
                .Select(cup => new DrinkHad(cup.Key.PlaceId, cup.Key.DrinkId, cup.Max()))
                .ToList(),
            Answers = member.Answers,
            IsModerator = member.Profile.Role != ProfileRole.Member,
            Standing = member.Profile.GetStanding(),
        };
    }
}

/// <param name="Prices">The latest one of each drink.</param>
internal sealed record PlaceCups(Guid PlaceId, IReadOnlyList<PaidPrice> Prices)
{
    /// <summary>Also the private ones. A row from before this was counted has at least one.</summary>
    public int Cups { get; init; } = 1;

    public IReadOnlyList<DrinkScore> Drinks { get; init; } = [];
}

internal sealed record DrinkScore(Guid DrinkId, decimal Score);

internal sealed record DrinkHad(Guid PlaceId, Guid DrinkId, DateTime At);

internal sealed record LatestCup(Guid? PlaceId, Guid? DrinkId, Guid? RecipeId, Reaction Reaction, DateTime LoggedAt)
{
    /// <summary>As the person typed it, when the drink is not on our list.</summary>
    public string? CustomDrink { get; init; }
}

/// <summary>What everyone's cups add, in memory.</summary>
internal sealed class Contributions(TableStorage storage)
{
    public const string MemberPartition = "member";

    public PartitionCache<Contribution> Rows { get; } = new(storage, Tables.ReadModels, MemberPartition);
}

internal sealed record PaidPrice(Guid DrinkId, decimal Price, DateTime PaidAt);
