using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.ReadModels;

/// <summary>Works out what everyone sees from what members logged. Running it again gives the same result.</summary>
internal sealed class ReadModelBuilder(TableStorage storage, Catalogue catalogue, Members members, Contributions contributions, TimeProvider timeProvider)
{
    private const string MemberPartition = Contributions.MemberPartition;
    private const int PeopleNeeded = 3;
    private const int DrinksPerPlace = 3;

    /// <summary>One person cannot take a cafe off the list for a drink, except a moderator.</summary>
    private const int NoesNeeded = 2;

    /// <summary>A place someone added shows to everyone once this many other people log a cup there.</summary>
    private const int OthersToConfirmPlace = 2;

    public Task UpdateMemberAsync(Guid profileId, CancellationToken cancellationToken) => TableStorage.RetryAsync(
        async () =>
        {
            // The version is read before the cups, so older cups never replace newer ones.
            var key = Catalogue.Key(profileId);
            var saved = await storage.FindAsync<Contribution>(Tables.ReadModels, MemberPartition, key, cancellationToken);
            var member = await members.LoadAsync(profileId, cancellationToken);
            if (member is null && saved is null)
            {
                return false;
            }

            // Someone who deleted their account keeps an empty row, so that every copy of the API sees the change.
            var contribution = member is null ? Contribution.None : Contribution.From(member);
            await storage.SaveAsync(
                Tables.ReadModels,
                MemberPartition,
                [saved is null ? Change.Add(key, contribution) : Change.Update(key, contribution, saved.ETag)],
                cancellationToken);
            return true;
        },
        cancellationToken);

    /// <summary>Starts over from everyone's own cups.</summary>
    public async Task RebuildAllAsync(CancellationToken cancellationToken)
    {
        var profiles = new List<Guid>();
        await foreach (var row in storage.Client(Tables.Members).QueryAsync<Azure.Data.Tables.TableEntity>(
            row => row.RowKey == Members.ProfileKey,
            select: [nameof(Azure.Data.Tables.TableEntity.PartitionKey)],
            cancellationToken: cancellationToken))
        {
            profiles.Add(Guid.Parse(row.PartitionKey));
        }

        foreach (var profile in profiles)
        {
            await UpdateMemberAsync(profile, cancellationToken);
        }

        await PublishAsync(cancellationToken);
    }

    /// <summary>Puts ratings, usual prices and counts on the places and recipes where they changed.</summary>
    public Task PublishAsync(CancellationToken cancellationToken) => TableStorage.RetryAsync(
        async () =>
        {
            // In this order, a save based on older cups always meets a newer version and is tried again.
            var places = await catalogue.Places.RefreshAsync(cancellationToken);
            var recipes = await catalogue.Recipes.RefreshAsync(cancellationToken);
            var people = await contributions.Rows.RefreshAsync(cancellationToken);

            await SaveAsync(Catalogue.PlacePartition, FindChangedPlaces(places, people), cancellationToken);
            await SaveAsync(Catalogue.RecipePartition, FindChangedRecipes(recipes, people), cancellationToken);
            await catalogue.Places.RefreshAsync(cancellationToken);
            await catalogue.Recipes.RefreshAsync(cancellationToken);
            return true;
        },
        cancellationToken);

    private async Task SaveAsync(string partition, IEnumerable<Change> changes, CancellationToken cancellationToken)
    {
        foreach (var batch in changes.Chunk(TableStorage.MaxChanges))
        {
            await catalogue.SaveAsync(partition, batch, cancellationToken);
        }
    }

    /// <summary>
    /// Counts each person's score for a drink at a place, and pulls drinks with few raters toward the average
    /// (as if 5 more people had given it), so one rave review cannot top the list. Hidden below 3 raters.
    /// People without a confirmed email address do not count, nor does the place's owner.
    /// </summary>
    private List<Change> FindChangedPlaces(
        IReadOnlyDictionary<Guid, Row<Place>> places,
        IReadOnlyDictionary<Guid, Row<Contribution>> contributions)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var visits = contributions
            .SelectMany(person => person.Value.Value.Places.Select(cups => (
                PersonId: person.Key,
                Counts: Counts(person.Value.Value),
                Cups: cups)))
            .Where(visit => places.ContainsKey(visit.Cups.PlaceId))
            .ToLookup(visit => visit.Cups.PlaceId);

        var counted = places.Values.ToDictionary(
            place => place.Value.Id,
            place => visits[place.Value.Id]
                .Where(visit => visit.Counts && visit.PersonId != place.Value.ClaimedByProfileId)
                .Select(visit => visit.Cups)
                .ToList());
        var drinkAverages = counted.Values.SelectMany(cups => cups)
            .SelectMany(cups => cups.Drinks)
            .GroupBy(drink => drink.DrinkId, drink => drink.Score)
            .ToDictionary(drink => drink.Key, drink => drink.Average());

        var served = FindServed(contributions.Values.Select(person => person.Value).ToList());
        var changes = new List<Change>();
        foreach (var row in places.Values)
        {
            var (place, cups) = (row.Value, counted[row.Value.Id]);
            var drinks = cups.SelectMany(cup => cup.Drinks)
                .GroupBy(drink => drink.DrinkId, drink => drink.Score)
                .Where(drink => drink.Count() >= PeopleNeeded)
                .OrderBy(drink => drink.Key)
                .Select(drink => new DrinkRating(drink.Key, Rate(drink.ToList(), drinkAverages[drink.Key]), drink.Count()))
                .ToList();
            var prices = FindUsualPrices(cups.SelectMany(cup => cup.Prices).Where(price => price.PaidAt >= now.AddMonths(-12)));
            var isConfirmed = place.Status == PlaceStatus.Pending
                && visits[place.Id].Count(visit => visit.PersonId != place.CreatedByProfileId) >= OthersToConfirmPlace;
            if (!isConfirmed && place.Prices.SequenceEqual(prices)
                && place.Drinks.SequenceEqual(drinks) && place.Served.SequenceEqual(served[place.Id]))
            {
                continue;
            }

            var changed = TableStorage.Copy(place);
            changed.Prices = prices;
            changed.Drinks = drinks;
            changed.Served = served[place.Id].ToList();
            if (isConfirmed)
            {
                changed.Status = PlaceStatus.Active;
                changed.UpdatedAt = now;
            }

            changes.Add(Change.Update(row.Key, changed, row.ETag));
        }

        return changes;
    }

    /// <summary>What people had and what they say, for each place and drink.</summary>
    private static ILookup<Guid, DrinkServed> FindServed(List<Contribution> people)
    {
        var had = people.SelectMany(person => person.Had).ToLookup(cup => (cup.PlaceId, cup.DrinkId), cup => cup.At);
        var said = people.SelectMany(person => person.Answers.Select(answer => (Answer: answer, person.IsModerator)))
            .ToLookup(said => (said.Answer.PlaceId, said.Answer.DrinkId));
        return had.Select(cups => cups.Key).Union(said.Select(answers => answers.Key))
            .OrderBy(key => key.DrinkId)
            .Select(key =>
            {
                var yes = said[key].Where(found => found.Answer.Serves).Select(found => found.Answer.AnsweredAt).ToList();
                var lastGood = had[key].Concat(yes).DefaultIfEmpty(DateTime.MinValue).Max();
                var noes = said[key].Where(found => !found.Answer.Serves && found.Answer.AnsweredAt > lastGood).ToList();
                return (key.PlaceId, Served: new DrinkServed(
                    key.DrinkId,
                    had[key].Any() ? had[key].Max() : null,
                    had[key].Count(),
                    yes.Count,
                    noes.Count >= NoesNeeded || noes.Exists(found => found.IsModerator)));
            })
            .ToLookup(found => found.PlaceId, found => found.Served);
    }

    private static decimal Rate(List<decimal> scores, decimal average) =>
        Math.Round((scores.Sum() + (5 * average)) / (scores.Count + 5), 1, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The middle half of what people paid. Prices far from the middle one are taken as typing mistakes.
    /// Needs 3 people, so nobody's own price shows.
    /// </summary>
    private static List<UsualPrice> FindUsualPrices(IEnumerable<PaidPrice> prices) => prices
        .GroupBy(price => price.DrinkId, price => price.Price)
        .Select(drink => (Id: drink.Key, Prices: WithoutMistakes(drink.Order().ToList())))
        .Where(drink => drink.Prices.Count >= PeopleNeeded)
        .Join(StartingLists.AllDrinks, drink => drink.Id, drink => drink.Id, (paid, drink) => (drink.Name, paid.Prices))
        .OrderByDescending(drink => drink.Prices.Count)
        .ThenBy(drink => drink.Name, StringComparer.Ordinal)
        .Take(DrinksPerPlace)
        .Select(drink => new UsualPrice(drink.Name, At(drink.Prices, 0.25), At(drink.Prices, 0.75)))
        .ToList();

    private static List<decimal> WithoutMistakes(List<decimal> prices)
    {
        var middle = At(prices, 0.5);
        return prices.FindAll(price => price >= middle / 2.5m && price <= middle * 2.5m);
    }

    private static decimal At(List<decimal> sorted, double share) => sorted[(int)Math.Ceiling(share * sorted.Count) - 1];

    /// <summary>
    /// Counts each person's own score for a recipe once, by the same rules as for places. The author's does not count.
    /// </summary>
    private List<Change> FindChangedRecipes(
        IReadOnlyDictionary<Guid, Row<Recipe>> recipes,
        IReadOnlyDictionary<Guid, Row<Contribution>> contributions)
    {
        var brews = contributions.Values
            .SelectMany(person => person.Value.Recipes)
            .GroupBy(recipe => recipe.Key, recipe => recipe.Value)
            .ToDictionary(recipe => recipe.Key, recipe => recipe.Sum());
        var scores = contributions
            .Where(person => Counts(person.Value.Value))
            .SelectMany(person => person.Value.Value.RecipeScores.Select(score => (PersonId: person.Key, RecipeId: score.Key, Score: score.Value)))
            .Where(vote => recipes.TryGetValue(vote.RecipeId, out var recipe) && recipe.Value.OwnerProfileId != vote.PersonId)
            .ToLookup(vote => vote.RecipeId, vote => vote.Score);
        var average = scores.SelectMany(votes => votes).DefaultIfEmpty().Average();

        var changes = new List<Change>();
        foreach (var row in recipes.Values)
        {
            var votes = scores[row.Value.Id].ToList();
            decimal? score = votes.Count >= PeopleNeeded ? Rate(votes, average) : null;
            var homeBrews = brews.GetValueOrDefault(row.Value.Id);
            if (row.Value.HomeBrews == homeBrews && row.Value.Raters == votes.Count && row.Value.CrowdScore == score)
            {
                continue;
            }

            var changed = TableStorage.Copy(row.Value);
            (changed.HomeBrews, changed.Raters, changed.CrowdScore) = (homeBrews, votes.Count, score);
            changes.Add(Change.Update(row.Key, changed, row.ETag));
        }

        return changes;
    }

    private static bool Counts(Contribution person) => person.Standing == ProfileStanding.Counts;
}
