using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class StreetFinderTest
{
    [Theory]
    [InlineData("Jalan Telawi 3, 59100, Kuala Lumpur", "Jalan Telawi 3")]
    [InlineData("No. 49, Jln Telawi 3", "Jalan Telawi 3")]
    [InlineData("49 Jln. Telawi 3 59100 Kuala Lumpur", "Jalan Telawi 3")]
    [InlineData("9, Jalan PJU 1A/42, Ara Permata, 47301, Petaling Jaya", "Jalan PJU 1A/42")]
    public async Task FindMiddle_AsksForTheStreetInTheAddress_NearTheArea(string address, string street)
    {
        var map = new FakeMap { Answer = FakeMap.Telawi };

        var (latitude, longitude) = (await Finder(map).FindMiddleAsync(address, "bangsar", default))!.Value;

        Assert.Equal((3.1314, 101.6709), (Math.Round(latitude, 4), Math.Round(longitude, 4)));
        var asked = Assert.Single(map.Asked);
        Assert.Contains($"&street={street}&viewbox=101.", asked);
        Assert.Contains("&bounded=1", asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bangsar")]
    [InlineData("D9-1-G, Dana 1 Commercial Centre, 47301, Petaling Jaya")]
    public async Task FindMiddle_WithoutAStreet_AsksNothing(string? address)
    {
        var map = new FakeMap { Answer = FakeMap.Telawi };

        Assert.Null(await Finder(map).FindMiddleAsync(address, "bangsar", default));
        Assert.Empty(map.Asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""[{"category":"shop","boundingbox":["3.13","3.131","101.67","101.671"]}]""")]
    // 4 km long: the middle says too little.
    [InlineData("""[{"category":"highway","boundingbox":["3.040","3.076","101.590","101.591"]}]""")]
    public async Task FindMiddle_WithoutAGoodAnswer_IsNothing(string? answer) =>
        Assert.Null(await Finder(new FakeMap { Answer = answer }).FindMiddleAsync("Jalan Telawi 3", "bangsar", default));

    [Fact]
    public async Task FindPositions_TellsFirst_ThenSavesOnlyTheMissingOnes()
    {
        await using var app = await TestApp.StartAsync();
        app.Map.Answer = FakeMap.Telawi;
        var (missing, known, closed, nowhere) = (NewPlace("Missing"), NewPlace("Known"), NewPlace("Closed"), NewPlace("Nowhere"));
        (known.Latitude, known.Longitude) = (3.1, 101.6);
        closed.Status = PlaceStatus.Closed;
        nowhere.Address = "Bangsar";
        foreach (var place in new[] { missing, known, closed, nowhere })
        {
            await app.AddAsync(Catalogue.PlacePartition, place.Id, place);
        }

        var told = await app.UseAsync((StreetPositions positions) => positions.FindAsync(save: false, default));
        Assert.Equal("Found, not saved: 1 of 2.", told[^1]);
        Assert.All(await app.PlacesAsync(), place => Assert.False(place.IsStreetPosition));

        Assert.Equal("Saved 1 of 2.", (await app.UseAsync((StreetPositions positions) => positions.FindAsync(save: true, default)))[^1]);
        var saved = (await app.PlacesAsync()).ToDictionary(place => place.Name);
        Assert.Equal((3.1314, true), (Math.Round(saved["Missing"].Latitude!.Value, 4), saved["Missing"].IsStreetPosition));
        Assert.Equal((3.1, false), (saved["Known"].Latitude, saved["Known"].IsStreetPosition));
        Assert.Null(saved["Closed"].Latitude);
        Assert.Null(saved["Nowhere"].Latitude);
    }

    private static Place NewPlace(string name)
    {
        var place = TestApp.NewPlace(name, DateTime.UtcNow);
        place.Address = "Jalan Telawi 3";
        return place;
    }

    private static StreetFinder Finder(FakeMap map) => new(new HttpClient(map), new StreetQueue(TimeProvider.System));
}
