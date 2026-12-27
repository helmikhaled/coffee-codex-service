using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Share;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class DrinkCardsTest
{
    [Fact]
    public async Task Draw_ShowsTheWinners()
    {
        var empty = await DrawAsync(new Answers());
        var full = await DrawAsync(new Answers(("Kopi Sudut", 9.1m), ("Rumah Arang Coffee Roasters and Bakery", 8.8m), ("Await Cafe 珈琲工坊", 8.4m), ("Fourth", 8m)));

        Assert.True(empty.IsComplete && full.IsComplete);
        Assert.NotEqual(empty.Jpeg, full.Jpeg);
    }

    [Fact]
    public async Task Draw_WhenTheScoresCannotBeRead_StillShowsTheDrink()
    {
        var card = await DrawAsync(new Answers { IsDown = true });

        Assert.False(card.IsComplete);
        Assert.NotEmpty(card.Jpeg);
    }

    private static async Task<CoffeeCodex.Application.Sharing.DrinkCard> DrawAsync(ICatalogSearch search, bool isMalay = false) =>
        (await new DrinkCards(search, TimeProvider.System, NullLogger<DrinkCards>.Instance)
            .DrawAsync(isMalay ? "caramel-macchiato" : "americano", isMalay ? "bandar-baru-bangi" : "bangsar", isMalay, CancellationToken.None))!;

    private sealed class Answers(params (string Name, decimal Score)[] winners) : ICatalogSearch
    {
        public bool IsDown { get; init; }

        public Task<DrinkPlacesDto?> FindForDrinkAsync(string slug, DrinkPlacesQuery query, CancellationToken cancellationToken) => IsDown
            ? throw new HttpRequestException("Down")
            : Task.FromResult<DrinkPlacesDto?>(new DrinkPlacesDto(
                DrinkSummaryDto.From(StartingLists.AllDrinks[0]),
                [.. winners.Select(winner => new DrinkPlaceDto(
                    new PlaceSummaryDto(Guid.NewGuid(), "slug", winner.Name, [], PlaceKind.Other, "Bangsar", null, null, null, false),
                    winner.Score, 3, null, null, 3, 0, null))],
                []));

        public Task<IReadOnlyList<AreaDto>> GetAreasAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SearchResultsDto> SearchAsync(CatalogQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<LatestCupDto>> GetLatestCupsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PlaceSummaryDto?> GetPlaceAsync(Guid id, bool includePending, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
