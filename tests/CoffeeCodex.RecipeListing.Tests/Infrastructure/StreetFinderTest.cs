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
    public async Task FindMiddle_AsksForTheStreetInTheAddress_NearTheArea(string address, string street)
    {
        var map = new FakeMap { Answer = FakeMap.Telawi };

        var (latitude, longitude) = (await Finder(map).FindMiddleAsync("Kopi", address, "bangsar", default))!.Value;

        Assert.Equal((3.1314, 101.6709), (Math.Round(latitude, 4), Math.Round(longitude, 4)));
        var asked = Assert.Single(map.Asked);
        Assert.Contains($"&street={street}&viewbox=101.", asked);
        Assert.Contains("&bounded=1", asked);
    }

    [Theory]
    [InlineData("38, Jalan SS21/58", "Jalan SS 21/58")]
    [InlineData("70,Jalan SS2/67, SS2, 47300 Petaling Jaya", "Jalan SS 2/67")]
    [InlineData("9, Jln PJU1A/42", "Jalan PJU 1A/42")]
    [InlineData("9, Jalan PJU 1A/42", "Jalan PJU 1A/42")]
    [InlineData("13, Jalan Plumbum U 7/U, Seksyen 7, 40000 Shah Alam", "Jalan Plumbum U7/U")]
    [InlineData("34, Jalan Selasih J U12/J, Shah Alam", "Jalan Selasih J U12/J")]
    [InlineData("1-11-G , Jalan Jalil Perkasa 13 Arked Esplanad, Bukit Jalil", "Jalan Jalil Perkasa 13")]
    [InlineData("26，jalan PJU 5/10 Dataran Sunway, Kota Damansara", "jalan PJU 5/10")]
    [InlineData("4, Lrg Enggang 17, Taman Keramat", "Lorong Enggang 17")]
    public async Task FindMiddle_WritesSectionsAsTheMapDoes(string address, string street)
    {
        var map = new FakeMap { Answer = $$"""[{"category":"highway","name":"{{street}}","boundingbox":["3.13","3.131","101.67","101.671"]}]""" };

        Assert.NotNull(await Finder(map).FindMiddleAsync("Kopi", address, "bangsar", default));
        Assert.Contains($"&street={street}&viewbox=", Assert.Single(map.Asked));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bangsar")]
    [InlineData("D9-1-G, Block C, 3rd Floor, SS 7, Seksyen 51, 47301, Petaling Jaya, Selangor")]
    public async Task FindMiddle_WithoutAStreetOrBuilding_AsksNothing(string? address)
    {
        var map = new FakeMap { Answer = FakeMap.Telawi };

        Assert.Null(await Finder(map).FindMiddleAsync("Kopi", address, "bangsar", default));
        Assert.Empty(map.Asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""[{"category":"shop","name":"Jalan Telawi 3","boundingbox":["3.13","3.131","101.67","101.671"]}]""")]
    // The next street.
    [InlineData("""[{"category":"highway","name":"Jalan Telawi 2","boundingbox":["3.13","3.131","101.67","101.671"]}]""")]
    // 4 km long: the middle says too little.
    [InlineData("""[{"category":"highway","name":"Jalan Telawi 3","boundingbox":["3.040","3.076","101.590","101.591"]}]""")]
    public async Task FindMiddle_WithoutAGoodAnswer_IsNothing(string? answer) =>
        Assert.Null(await Finder(new FakeMap { Answer = answer }).FindMiddleAsync("Kopi", "Jalan Telawi 3", "bangsar", default));

    [Theory]
    [InlineData("Foremula", "D9-1-G, Dana 1 Commercial Centre, Jalan PJU 1A/46, 47301, Petaling Jaya", 2)]
    [InlineData("Foremula", "D9-1-G, Dana 1 Commercial Centre, 47301, Petaling Jaya", 1)]
    [InlineData("Foremula @ Dana 1 Commercial Centre", null, 1)]
    public async Task FindMiddle_WithoutTheStreet_LooksForTheBuildingByItsExactName(string name, string? address, int questions)
    {
        var map = new FakeMap { Answer = "[]", BuildingAnswer = FakeMap.Dana };

        var (latitude, longitude) = (await Finder(map).FindMiddleAsync(name, address, "ara-damansara", default))!.Value;

        Assert.Equal((3.1108, 101.5834), (Math.Round(latitude, 4), Math.Round(longitude, 4)));
        Assert.Equal(questions, map.Asked.Count);
        Assert.Contains("&q=Dana 1 Commercial Centre&viewbox=101.", map.Asked[^1]);
    }

    [Fact]
    public async Task FindMiddle_WithoutTheFirstStreet_AsksForTheSecond()
    {
        var map = new FakeMap { Answer = FakeMap.Telawi };

        Assert.NotNull(await Finder(map).FindMiddleAsync("Kopi", "13 Jalan Barat, Off, Jln Telawi 3, 59100 Kuala Lumpur", "bangsar", default));
        Assert.Contains("&street=Jalan Barat&", map.Asked[0]);
        Assert.Contains("&street=Jalan Telawi 3&", map.Asked[1]);
    }

    [Fact]
    public async Task FindMiddle_AsksForAtMostTwoBuildings()
    {
        var map = new FakeMap { Answer = "[]" };

        Assert.Null(await Finder(map).FindMiddleAsync("Kopi", "Menara Satu, Wisma Dua, Plaza Tiga", "bangsar", default));
        Assert.Equal(2, map.Asked.Count);
    }

    [Fact]
    public async Task NightlyJob_FindsAPosition_ThatTheMapDidNotGiveBefore()
    {
        await using var app = await TestApp.StartAsync();
        var place = NewPlace("Missing");
        await app.AddAsync(Catalogue.PlacePartition, place.Id, place);

        app.Map.Answer = FakeMap.Telawi;
        await app.Nightly.RunIfDueAsync(default);
        await app.Nightly.RunIfDueAsync(default);

        Assert.True((await app.PlacesAsync()).Single().IsStreetPosition);
        Assert.Single(app.Map.Asked);
    }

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
