using CoffeeCodex.Application;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class PlaceModerationTest : IAsyncLifetime
{
    private static readonly DateTime LongAgo = DateTime.UtcNow.AddDays(-30);

    private TestApp _app = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        await _app.AddPersonAsync("mod", LongAgo, ProfileRole.Moderator);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task ATwin_IsHidden_AndCanComeBack()
    {
        var kept = await AddAsync("Kopi Twin");
        var twin = await AddAsync("Kopi Twin", place => place.Latitude += 0.0005);
        var detail = await DetailAsync(kept);
        Assert.Equal((twin, 56, false), (Assert.Single(detail.Twins).Place.Id, detail.Twins[0].Metres, detail.Twins[0].IsRoughly));

        await UseAsync(places => places.SetStatusAsync("mod", twin, new(PlaceStatus.Hidden, kept), default));
        Assert.Empty((await DetailAsync(kept)).Twins);
        Assert.Equal(PlaceStatus.Hidden, (await PlaceAsync(twin)).Status);
        await RefusedAsync(RefusalReason.Changed, places => places.SetStatusAsync("mod", kept, new(PlaceStatus.Hidden, twin), default));

        await UseAsync(places => places.SetStatusAsync("mod", twin, new(PlaceStatus.Active, null), default));
        Assert.Single((await DetailAsync(kept)).Twins);
        Assert.Equal(["Hidden to Active", $"Active to Hidden, same as {kept}"], await NotesAsync());
    }

    [Fact]
    public async Task TwoRealPlaces_NoLongerCountAsTwins()
    {
        var one = await AddAsync("Kopi Twin");
        var other = await AddAsync("Kopi Twin");
        await UseAsync(places => places.SetDifferentAsync("mod", other, one, default));
        Assert.Empty((await DetailAsync(one)).Twins);
        Assert.Empty((await DetailAsync(other)).Twins);
        Assert.Empty((await DetailAsync(one)).Place.Attention);
        await RefusedAsync(RefusalReason.Invalid, places => places.SetDifferentAsync("mod", one, one, default));
        await RefusedAsync(RefusalReason.NotFound, places => places.SetDifferentAsync("mod", one, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task AnAddress_IsCheckedOnTheMap_BeforeItIsSaved()
    {
        _app.Map.Answer = FakeMap.Telawi;
        var id = await AddAsync("Kopi Lost", place => (place.Latitude, place.Longitude, place.Address) = (null, null, "Somewhere"));
        var found = await CheckAsync(id, " 5, Jalan Telawi 3, 59100 ");
        Assert.Equal(("Jalan Telawi 3", true, true), (found.Found, found.Latitude is not null, found.HasAnswer));
        Assert.Equal("Somewhere", (await PlaceAsync(id)).Address);

        await UseAsync(places => places.SetAddressAsync("mod", id, new(" 5, Jalan Telawi 3, 59100 ", found.Latitude, found.Longitude), default));
        var place = await PlaceAsync(id);
        Assert.Equal(("5, Jalan Telawi 3, 59100", found.Latitude, true), (place.Address, place.Latitude, place.IsStreetPosition));

        // Without a street that is right, the spot of the wrong one goes.
        await UseAsync(places => places.SetAddressAsync("mod", id, new("Jalan Tiada", null, null), default));
        Assert.Null((await PlaceAsync(id)).Latitude);
        Assert.Equal("Was: 5, Jalan Telawi 3, 59100", (await NotesAsync())[0]);

        await RefusedAsync(RefusalReason.Invalid, places => places.SetAddressAsync("mod", id, new("Lebuh Chulia, 10200 Penang", null, null), default));
        await RefusedAsync(RefusalReason.Invalid, places => places.SetAddressAsync("mod", id, new("Jalan Telawi 3", 5.4164, 100.3327), default));
        await RefusedAsync(RefusalReason.Invalid, places => places.CheckAddressAsync(id, new(" "), default));
    }

    [Fact]
    public async Task AnAddressThatIsNotFound_SaysWhy()
    {
        var id = await AddAsync("Kopi Lost");
        Assert.False((await CheckAsync(id, "Jalan Telawi 3")).HasAnswer);

        _app.Map.Answer = "[]";
        var unknown = await CheckAsync(id, "5, Jalan Tiada, Wisma Tiada");
        Assert.Equal((null, true), (unknown.Found, unknown.HasAnswer));
        Assert.Equal(["Jalan Tiada", "Wisma Tiada"], unknown.Unknown);

        _app.Map.Answer = """[{"category":"highway","name":"Jalan Panjang","boundingbox":["3.10","3.14","101.67","101.68"]}]""";
        Assert.Equal(["Jalan Panjang"], (await CheckAsync(id, "Jalan Panjang")).TooLong);
    }

    [Fact]
    public async Task AnExactSpot_StaysWithANewAddress_AndATypedOneIsNotInTheOpenList()
    {
        var id = await AddAsync("Kopi Lost", place => (place.Latitude, place.Longitude, place.IsStreetPosition) = (3.12, 101.66, true));
        await UseAsync(places => places.SetPositionAsync("mod", id, new(3.1301, 101.6712, IsTyped: false), default));
        await UseAsync(places => places.SetAddressAsync("mod", id, new("Jalan Tiada", null, null), default));
        var place = await PlaceAsync(id);
        Assert.Equal((3.1301, 101.6712, false), (place.Latitude, place.Longitude, place.IsStreetPosition));
        Assert.Contains("Was: 3.12000, 101.66000", await NotesAsync());
        Assert.Equal(3.1301, await OpenLatitudeAsync());

        await UseAsync(places => places.SetPositionAsync("mod", id, new(3.1302, 101.6713, IsTyped: true), default));
        Assert.Equal(3.1302, (await PlaceAsync(id)).Latitude);
        Assert.Null(await OpenLatitudeAsync());
        await RefusedAsync(RefusalReason.Invalid, places => places.SetPositionAsync("mod", id, new(5.4164, 100.3327, true), default));

        async Task<double?> OpenLatitudeAsync() =>
            Assert.Single((await _app.UseAsync((IPlaceImporter importer) => importer.ExportAsync(default))).Places).Latitude;
    }

    [Fact]
    public async Task APlaceFromTheMap_FollowsTheMap_ButCanClose()
    {
        var id = await AddAsync("Kopi Map", place => place.OsmId = "node/1");
        await RefusedAsync(RefusalReason.Invalid, places => places.SetAddressAsync("mod", id, new("Jalan Telawi 3", null, null), default));
        await RefusedAsync(RefusalReason.Invalid, places => places.SetPositionAsync("mod", id, new(3.13, 101.67, false), default));
        await RefusedAsync(RefusalReason.Invalid, places => places.SetStatusAsync("mod", id, new(PlaceStatus.Pending, null), default));
        await RefusedAsync(RefusalReason.NotFound, places => places.SetStatusAsync("mod", Guid.NewGuid(), new(PlaceStatus.Closed, null), default));
        Assert.Empty(await NotesAsync());

        await UseAsync(places => places.SetStatusAsync("mod", id, new(PlaceStatus.Closed, null), default));
        Assert.Equal(PlaceStatus.Closed, (await PlaceAsync(id)).Status);
    }

    private async Task<Guid> AddAsync(string name, Action<Place>? change = null)
    {
        var place = TestApp.NewPlace(name, LongAgo);
        (place.Latitude, place.Longitude) = (3.1291, 101.6711);
        change?.Invoke(place);
        await _app.AddAsync(Catalogue.PlacePartition, place.Id, place);
        return place.Id;
    }

    private Task<bool> UseAsync(Func<IPlaceModeration, Task> use) => _app.UseAsync(async (IPlaceModeration places) =>
    {
        await use(places);
        return true;
    });

    private async Task RefusedAsync(RefusalReason reason, Func<IPlaceModeration, Task> use) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<RefusedException>(() => UseAsync(use))).Reason);

    private Task<AddressCheckDto> CheckAsync(Guid id, string address) =>
        _app.UseAsync((IPlaceModeration places) => places.CheckAddressAsync(id, new(address), default));

    private async Task<PlaceDetailDto> DetailAsync(Guid id) =>
        (await _app.UseAsync((IOverview overview) => overview.GetPlaceAsync(id, default)))!;

    private async Task<Place> PlaceAsync(Guid id) => (await _app.PlacesAsync()).Single(place => place.Id == id);

    private async Task<List<string?>> NotesAsync() =>
        (await _app.Storage.ListAsync(Tables.Moderation, $"log_{DateTime.UtcNow:yyyy-MM}", default))
            .ConvertAll(row => TableStorage.ToRow<ModerationLogEntry>(row).Value.Note);
}
