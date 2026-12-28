using CoffeeCodex.Application;
using CoffeeCodex.Application.Moderation;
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
    public async Task ANewAddress_BringsTheMiddleOfItsStreet()
    {
        _app.Map.Answer = FakeMap.Telawi;
        var id = await AddAsync("Kopi Lost", place => (place.Latitude, place.Longitude, place.Address) = (null, null, "Somewhere"));
        await UseAsync(places => places.SetAddressAsync("mod", id, new(" 5, Jalan Telawi 3, 59100 "), default));
        var place = await PlaceAsync(id);
        Assert.Equal(("5, Jalan Telawi 3, 59100", true, true), (place.Address, place.Latitude is not null, place.IsStreetPosition));

        // A street that the map does not know takes the position of the wrong one away.
        await UseAsync(places => places.SetAddressAsync("mod", id, new("Jalan Tiada"), default));
        Assert.Null((await PlaceAsync(id)).Latitude);
        Assert.Equal("Was: 5, Jalan Telawi 3, 59100", (await NotesAsync())[0]);

        await RefusedAsync(RefusalReason.Invalid, places => places.SetAddressAsync("mod", id, new("Lebuh Chulia, 10200 Penang"), default));
        await RefusedAsync(RefusalReason.Invalid, places => places.SetAddressAsync("mod", id, new(" "), default));
    }

    [Fact]
    public async Task SomeoneWhoStandsThere_GivesTheExactPosition_WhichANewAddressKeeps()
    {
        var id = await AddAsync("Kopi Lost", place => (place.Latitude, place.Longitude, place.IsStreetPosition) = (3.12, 101.66, true));
        await UseAsync(places => places.SetPositionAsync("mod", id, new(3.1301, 101.6712), default));
        await UseAsync(places => places.SetAddressAsync("mod", id, new("Jalan Tiada"), default));
        var place = await PlaceAsync(id);
        Assert.Equal((3.1301, 101.6712, false), (place.Latitude, place.Longitude, place.IsStreetPosition));
        Assert.Contains("Was: 3.12000, 101.66000", await NotesAsync());
        await RefusedAsync(RefusalReason.Invalid, places => places.SetPositionAsync("mod", id, new(5.4164, 100.3327), default));
    }

    [Fact]
    public async Task APlaceFromTheMap_FollowsTheMap_ButCanClose()
    {
        var id = await AddAsync("Kopi Map", place => place.OsmId = "node/1");
        await RefusedAsync(RefusalReason.Invalid, places => places.SetAddressAsync("mod", id, new("Jalan Telawi 3"), default));
        await RefusedAsync(RefusalReason.Invalid, places => places.SetPositionAsync("mod", id, new(3.13, 101.67), default));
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

    private async Task<PlaceDetailDto> DetailAsync(Guid id) =>
        (await _app.UseAsync((IOverview overview) => overview.GetPlaceAsync(id, default)))!;

    private async Task<Place> PlaceAsync(Guid id) => (await _app.PlacesAsync()).Single(place => place.Id == id);

    private async Task<List<string?>> NotesAsync() =>
        (await _app.Storage.ListAsync(Tables.Moderation, $"log_{DateTime.UtcNow:yyyy-MM}", default))
            .ConvertAll(row => TableStorage.ToRow<ModerationLogEntry>(row).Value.Note);
}
