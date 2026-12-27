using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Moderation;

/// <summary>Works from the same rows as the ratings, so it shows exactly who is behind one.</summary>
internal sealed class YoungScores(
    Catalogue catalogue,
    Contributions contributions,
    TableStorage storage,
    TimeProvider timeProvider) : IYoungScores
{
    private static readonly TimeSpan Young = TimeSpan.FromHours(48);

    public async Task<YoungScoresDto> GetAsync(CancellationToken cancellationToken)
    {
        var places = await catalogue.Places.RefreshAsync(cancellationToken);
        var people = await contributions.Rows.RefreshAsync(cancellationToken);
        var since = timeProvider.GetUtcNow().UtcDateTime - Young;

        var scores = people.Where(person => person.Value.Value.Standing == ProfileStanding.Counts)
            .SelectMany(person => person.Value.Value.Places.SelectMany(cups =>
                cups.Drinks.Select(drink => (Key: (cups.PlaceId, drink.DrinkId), PersonId: person.Key))))
            .Where(score => places.TryGetValue(score.Key.PlaceId, out var place) && place.Value.ClaimedByProfileId != score.PersonId)
            .ToLookup(score => score.Key, score => score.PersonId);
        var young = places.Values.SelectMany(place => place.Value.Drinks.Select(rating => (Place: place.Value, Rating: rating)))
            .Select(found => (
                found.Place,
                found.Rating,
                People: scores[(found.Place.Id, found.Rating.DrinkId)].Where(id => people[id].Value.JoinedAt > since).ToList()))
            .Where(found => found.People.Count * 2 > found.Rating.Raters)
            .ToList();
        var leftOut = people.Where(person => person.Value.Value.Standing == ProfileStanding.LeftOut).Select(person => person.Key).ToList();

        var shown = new Dictionary<Guid, ScorerDto>();
        foreach (var id in young.SelectMany(found => found.People).Concat(leftOut).Distinct())
        {
            var profile = await storage.FindAsync<Profile>(Tables.Members, Catalogue.Key(id), Members.ProfileKey, cancellationToken);
            if (profile is not null)
            {
                shown[id] = new ScorerDto(id, profile.Value.DisplayName, profile.Value.CreatedAt, people[id].Value.CupCount);
            }
        }

        return new YoungScoresDto(
            young.Select(found => new YoungScoreDto(
                    found.Place.Id,
                    found.Place.Name,
                    StartingLists.AreaName(found.Place.AreaSlug),
                    StartingLists.AllDrinks.Single(drink => drink.Id == found.Rating.DrinkId).Name,
                    found.Rating.Score,
                    found.Rating.Raters,
                    Show(found.People)))
                .OrderByDescending(score => score.Rating)
                .ThenBy(score => score.Place, StringComparer.Ordinal)
                .ToList(),
            Show(leftOut));

        List<ScorerDto> Show(IEnumerable<Guid> ids) =>
            ids.Where(shown.ContainsKey).Select(id => shown[id]).OrderByDescending(person => person.JoinedAt).ToList();
    }
}
