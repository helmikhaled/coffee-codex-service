using System.Diagnostics;
using System.Text;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Import and search.</summary>
public sealed class PlacesTest : IAsyncLifetime
{
    private const string SengHuat = "Kedai Kopi Seng Huat";

    private const string MapData =
        """
        {"elements":[
          {"type":"node","id":1,"lat":3.1311,"lon":101.6691,"tags":{"amenity":"restaurant","name":"Kedai Kopi Seng Huat","name:zh":"成发茶室","addr:street":"Jalan Telawi"}},
          {"type":"node","id":2,"lat":3.1312,"lon":101.6692,"tags":{"name":"Zus Coffee","brand":"ZUS Coffee"}},
          {"type":"node","id":3,"lat":3.1313,"lon":101.6693,"tags":{"name":"ZUS Coffee","brand":"ZUS Coffee"}},
          {"type":"way","id":4,"center":{"lat":3.1171,"lon":101.6211},"tags":{"name":"Café Contoh Roasters"}},
          {"type":"node","id":5,"lat":3.1172,"lon":101.6212,"tags":{"name":"Restoran Contoh","cuisine":"mamak"}},
          {"type":"node","id":6,"lat":5.41,"lon":100.33,"tags":{"name":"Penang Kopitiam"}}
        ]}
        """;

    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.StartAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Import_Repeated_UpdatesWithoutDuplicatesOrReopening()
    {
        Assert.Equal(new PlaceImportResult(5, 0, 1, 0), await ImportAsync(MapData));
        Assert.Equal(new PlaceImportResult(0, 0, 1, 0), await ImportAsync(MapData));

        Assert.Equal(
            ["cafe-contoh-roasters-ss2", "kedai-kopi-seng-huat-bangsar", "restoran-contoh-ss2", "zus-coffee-bangsar", "zus-coffee-bangsar-n3"],
            (await _app.PlacesAsync()).Select(place => place.Slug).Order(StringComparer.Ordinal));
        var closed = (await _app.Catalogue.Places.RefreshAsync(default)).Values.Single(row => row.Value.OsmId == "node/5");
        var hidden = TableStorage.Copy(closed.Value);
        hidden.Status = PlaceStatus.Hidden;
        await _app.Catalogue.SaveAsync(Catalogue.PlacePartition, [Change.Update(closed.Key, hidden, closed.ETag)], default);

        var changed = MapData.Replace("Café Contoh Roasters", "Kafe Baharu").Replace("\"id\":1,", "\"id\":99,");
        Assert.Equal(new PlaceImportResult(1, 1, 1, 1), await ImportAsync(changed));

        var places = await _app.PlacesAsync();
        var renamed = places.Single(place => place.OsmId == "way/4");
        Assert.Equal(("Kafe Baharu", "cafe-contoh-roasters-ss2"), (renamed.Name, renamed.Slug));
        Assert.Equal(PlaceStatus.Hidden, places.Single(place => place.OsmId == "node/5").Status);
        Assert.Equal(6, places.Count);
    }

    [Fact]
    public async Task Import_IncompleteAnswer_ChangesNothing()
    {
        await Assert.ThrowsAsync<MapDataException>(() => ImportAsync(MapData.Replace("]}", "],\"remark\":\"timed out\"}")));
        await Assert.ThrowsAsync<MapDataException>(() => ImportAsync("<html>busy</html>"));

        Assert.Empty(await _app.PlacesAsync());
    }

    [Fact]
    public async Task Search_FindsPartsTyposOtherNamesAndAreas()
    {
        await ImportAsync(MapData);

        foreach (var query in new[] { "seng huat", "seng haut", "成发", "Kopi SENG", "huat bangsar" })
        {
            Assert.Equal(SengHuat, (await PlacesAsync(query)).FirstOrDefault());
        }

        Assert.Equal(2, (await PlacesAsync("zus")).Count);
        Assert.Equal(["Café Contoh Roasters"], await PlacesAsync("cafe contoh"));
        Assert.Empty(await PlacesAsync("xyzzy"));
        Assert.Empty(await PlacesAsync("seng huat", "ss2"));
        Assert.Equal(["Café Contoh Roasters", "Restoran Contoh"], await PlacesAsync(null, "petaling-jaya"));

        Assert.Equal("Cham", (await SearchAsync("yuen yeung")).Drinks[0].Name);
        Assert.Equal("Americano", (await SearchAsync("long black")).Drinks[0].Name);
        Assert.Equal("Teh Tarik", (await SearchAsync("teh trik")).Drinks[0].Name);
    }

    [Fact]
    public async Task Search_WithThousandsOfPlaces_IsFast()
    {
        await ImportAsync(MapData);
        foreach (var batch in Enumerable.Range(1, 5000).Chunk(TableStorage.MaxChanges))
        {
            await _app.Catalogue.SaveAsync(
                Catalogue.PlacePartition,
                batch.Select(number => TestApp.NewPlace($"Filler {number}", DateTime.UtcNow, $"filler cafe number {number} {Guid.NewGuid():N}"))
                    .Select(place => Change.Add(Catalogue.Key(place.Id), place))
                    .ToList(),
                default);
        }

        await _app.Catalogue.Places.RefreshAsync(default);
        await SearchAsync("warm up");
        var stopwatch = Stopwatch.StartNew();
        var results = await SearchAsync("seng haut");

        Assert.Equal(SengHuat, results.Places[0].Name);
        Assert.InRange(stopwatch.ElapsedMilliseconds, 0, 300);
        Assert.Equal((30, 5000), ((await SearchAsync("filler")).Places.Count, (await SearchAsync("filler")).PlaceTotal));
    }

    private async Task<PlaceImportResult> ImportAsync(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return await _app.UseAsync((IPlaceImporter importer) => importer.ImportAsync(stream, default));
    }

    private Task<SearchResultsDto> SearchAsync(string? query, string? area = null) =>
        _app.UseAsync((ICatalogSearch search) => search.SearchAsync(new CatalogQuery(query, area), default));

    private async Task<List<string>> PlacesAsync(string? query, string? area = null) =>
        (await SearchAsync(query, area)).Places.Select(place => place.Name).ToList();
}
