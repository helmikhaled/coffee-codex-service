using System.Net;
using CoffeeCodex.Application;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Places;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class GoogleLinkTest
{
    [Theory]
    // What the link for Coffee Stain in Bangsar leads to.
    [InlineData("https://www.google.com/search?cs=1&kgmid=/g/11xc_hq7nq&q=Coffee+Stain+Bangsar&source=sh/x/loc", "Coffee Stain Bangsar", "bangsar")]
    // From the Google Maps app, with the address after the name.
    [InlineData("https://maps.google.com/?q=VCR,+2,+Jalan+Galloway,+Bukit+Bintang,+50150+Kuala+Lumpur&ftid=0x1:0x2", "VCR", "bukit-bintang")]
    [InlineData("https://www.google.com/maps?q=Kedai+Kopi+Lama,+Jalan+Klang+Lama,+58000+Kuala+Lumpur", "Kedai Kopi Lama", "kuala-lumpur")]
    // From Google Maps on a computer. The pin says SS2 and the text does not.
    [InlineData("https://www.google.com/maps/place/Caf%C3%A9+O'Briens/@3.1,101.6,17z/data=!3m1!4b1!4m6!3m5!1s0x1:0x2!8m2!3d3.1172!4d101.6212!16s", "Café O'Briens", "ss2")]
    [InlineData("https://www.google.com/maps/search/?api=1&query=Kopi+One", "Kopi One", null)]
    [InlineData("https://www.google.com.my/maps/place/成发茶室/", "成发茶室", null)]
    // Outside Klang Valley.
    [InlineData("https://www.google.com/maps/place/Kopi+Penang/data=!3d5.4141!4d100.3288", "Kopi Penang", null)]
    public void Read_TakesTheNameAndArea(string link, string name, string? areaSlug)
    {
        var place = GoogleLink.Read(new Uri(link))!;

        Assert.Equal((name, areaSlug), (place.Name, place.AreaSlug));
    }

    [Theory]
    [InlineData("https://www.google.com/maps/place/Kopi+Penang/data=!3d5.4141!4d100.3288", true)]
    [InlineData("https://maps.google.com/?q=Kopi+Penang,+12,+Lebuh+Chulia,+10200+George+Town&ftid=0x1:0x2", true)]
    // The pin counts more than the text.
    [InlineData("https://www.google.com/maps/place/Kopi+Bangsar/data=!3d5.4141!4d100.3288", true)]
    [InlineData("https://www.google.com/maps/place/Kopi+Penang/data=!3d3.1308!4d101.6709", false)]
    [InlineData("https://maps.google.com/?q=VCR,+2,+Jalan+Galloway,+50150+Kuala+Lumpur&ftid=0x1:0x2", false)]
    // A name alone does not tell.
    [InlineData("https://www.google.com/search?q=Kopi+Penang", false)]
    public void Read_TellsWhenAPlaceIsOutsideKlangValley(string link, bool isOutside)
    {
        var place = GoogleLink.Read(new Uri(link))!;

        Assert.Equal(isOutside, place.IsOutside);
        Assert.False(place.IsOutside && place.AreaSlug is not null);
    }

    [Theory]
    [InlineData("Kopitiam Ah Seng", PlaceKind.Kopitiam)]
    [InlineData("Starbucks Bangsar", PlaceKind.ChainOutlet)]
    [InlineData("Coffee Stain", PlaceKind.Other)]
    public void Read_SuggestsTheType(string name, PlaceKind kind) =>
        Assert.Equal(kind, GoogleLink.Read(new Uri($"https://www.google.com/search?q={Uri.EscapeDataString(name)}"))!.Kind);

    [Theory]
    [InlineData("https://www.google.com/maps?q=3.131,101.669")]
    [InlineData("https://www.google.com/maps/place/3%C2%B007'48.1%22N+101%C2%B040'08.4%22E/@3.13,101.66,17z")]
    [InlineData("https://www.google.com/maps/place/4MJ9%2B5V+Bangsar")]
    [InlineData("https://www.google.com/maps/@3.13,101.66,17z")]
    [InlineData("https://www.google.com/share.google?q=SraiVzWHcdHcGgV0B")]
    [InlineData("https://www.google.com/search?tbm=isch")]
    [InlineData("https://www.google.com/url?q=https://example.com")]
    public void Read_WithoutAPlaceName_IsNothing(string link) => Assert.Null(GoogleLink.Read(new Uri(link)));

    [Fact]
    public async Task Reader_FollowsTheSharedLink_AndStopsBeforeThePage()
    {
        var google = new FakeWeb
        {
            ["https://share.google/SraiVzWHcdHcGgV0B"] = "https://www.google.com/share.google?q=SraiVzWHcdHcGgV0B",
            ["https://www.google.com/share.google?q=SraiVzWHcdHcGgV0B"] = "/search?kgmid=/g/1&q=Coffee+Stain+Bangsar",
        };

        var place = await google.ReadAsync("Coffee Stain Bangsar http://share.google/SraiVzWHcdHcGgV0B");

        Assert.Equal(new PlaceFromLink("Coffee Stain Bangsar", PlaceKind.Other, "bangsar"), place);
        Assert.Equal(google.Keys, google.Opened);
    }

    private const string MapsLink = "https://maps.app.goo.gl/4z4vFgUAQ62DSGad9";
    private const string MapsPage = "https://www.google.com/maps/place/Coffee+Stain+Bangsar/@3.130845,101.6660708,17z/data=!3m1!4b1!8m2!3d3.130845!4d101.6709417!16s";

    [Fact]
    public async Task Reader_FindsTheStreetOfAPin_WithoutTheBuildingNumber()
    {
        var web = new FakeWeb
        {
            [MapsLink] = MapsPage,
            Street = """{"address":{"house_number":"49","road":"Jalan Telawi 3","suburb":"Bangsar","city":"Kuala Lumpur","postcode":"59100"}}""",
        };

        var place = await web.ReadAsync(MapsLink);

        Assert.Equal(new PlaceFromLink("Coffee Stain Bangsar", PlaceKind.Other, "bangsar", "Jalan Telawi 3, 59100, Kuala Lumpur"), place);
        Assert.Contains("lat=3.130845&lon=101.6709417", Assert.Single(web.StreetsAsked));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("""{"error":"Unable to geocode"}""")]
    [InlineData("""{"address":{"city":"Kuala Lumpur"}}""")]
    public async Task Reader_WithoutAStreet_StillGivesTheRest(string? answer)
    {
        var place = await new FakeWeb { [MapsLink] = MapsPage, Street = answer }.ReadAsync(MapsLink);

        Assert.Equal(new PlaceFromLink("Coffee Stain Bangsar", PlaceKind.Other, "bangsar"), place);
    }

    [Fact]
    public async Task Reader_UsesTheAddressInAMapsLink_ButNotTheRestOfASearch()
    {
        var web = new FakeWeb();

        Assert.Equal(
            "2, Jalan Galloway, 50150 Kuala Lumpur",
            (await web.ReadAsync("https://maps.google.com/?q=VCR,+2,+Jalan+Galloway,+50150+Kuala+Lumpur&ftid=0x1:0x2")).Address);
        Assert.Null((await web.ReadAsync("https://www.google.com/search?q=VCR,+best+coffee")).Address);
        Assert.Empty(web.StreetsAsked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Coffee Stain")]
    [InlineData("https://example.com/maps/place/Kopi")]
    [InlineData("https://share.google.example.com/abc")]
    [InlineData("https://share.google@example.com/abc")]
    [InlineData("https://share.google:8443/abc")]
    [InlineData("https://goo.gl/abc")]
    [InlineData("http://169.254.169.254/metadata")]
    [InlineData("http://localhost:5078/me")]
    public async Task Reader_NeverOpensOtherSites(string? text)
    {
        var web = new FakeWeb();

        await RefusedAsync(web, text);

        Assert.Empty(web.Opened);
    }

    [Theory]
    [InlineData("https://example.com/maps/place/Kopi")]
    [InlineData("http://169.254.169.254/metadata")]
    [InlineData("http://www.google.com/search?q=Kopi")]
    [InlineData("https://share.google/again")]
    [InlineData(null)]
    public async Task Reader_RefusesAShortLinkThatLeadsElsewhere(string? target)
    {
        var web = new FakeWeb { ["https://share.google/abc"] = target, ["https://share.google/again"] = "https://share.google/again" };

        await RefusedAsync(web, "https://share.google/abc");

        Assert.All(web.Opened, link => Assert.StartsWith("https://share.google/", link));
        Assert.InRange(web.Opened.Count, 1, 4);
    }

    [Fact]
    public async Task Reader_WhenGoogleDoesNotAnswer_Refuses()
    {
        await RefusedAsync(new FakeWeb { Failure = new HttpRequestException() }, "https://maps.app.goo.gl/abc");
        await RefusedAsync(new FakeWeb { Failure = new TaskCanceledException() }, "https://maps.app.goo.gl/abc");
    }

    private static async Task RefusedAsync(FakeWeb web, string? text) =>
        Assert.Equal(RefusalReason.Invalid, (await Assert.ThrowsAsync<RefusedException>(() => web.ReadAsync(text))).Reason);

    /// <summary>Redirects by address. A null target is a page.</summary>
    private sealed class FakeWeb : Dictionary<string, string?>
    {
        private readonly Handler _handler;

        public FakeWeb() => _handler = new Handler(this);

        public List<string> Opened { get; } = [];

        public Exception? Failure { get; init; }

        /// <summary>OpenStreetMap's answer. Null when it is down.</summary>
        public string? Street { get; init; }

        public List<string> StreetsAsked { get; } = [];

        public async Task<PlaceFromLink> ReadAsync(string? text)
        {
            using var http = new HttpClient(_handler, disposeHandler: false);
            return await new GoogleLinkReader(http, new StreetFinder(http, new StreetQueue(TimeProvider.System))).ReadAsync(text, default);
        }

        private sealed class Handler(FakeWeb web) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var link = request.RequestUri!.AbsoluteUri;
                if (request.RequestUri.Host == "nominatim.openstreetmap.org")
                {
                    web.StreetsAsked.Add(link);
                    return Task.FromResult(web.Street is null
                        ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                        : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(web.Street, null, "application/json") });
                }

                web.Opened.Add(link);
                if (web.Failure is not null)
                {
                    throw web.Failure;
                }

                var response = new HttpResponseMessage(web[link] is null ? HttpStatusCode.OK : HttpStatusCode.Found);
                response.Headers.Location = web[link] is { } target ? new Uri(target, UriKind.RelativeOrAbsolute) : null;
                return Task.FromResult(response);
            }
        }
    }
}
